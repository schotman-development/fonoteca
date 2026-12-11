using Fonoteca.Library.Browsing;
using Fonoteca.Library.Index;
using Fonoteca.Library.Quality;
using Fonoteca.Library.Scan;
using Microsoft.EntityFrameworkCore;

namespace Fonoteca.Library.Catalogue;

internal sealed class LibraryFiles(LibraryOptions options, IDbContextFactory<LibraryDbContext> database) : ILibraryFiles
{
    public async Task<FolderPage?> FindFolderAsync(string? folderId, MusicScope scope, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        if (folderId is null)
        {
            var entries = await FolderEntriesAsync(context, null, scope, cancellationToken).ConfigureAwait(false);
            return new FolderPage(null, "Files", null, [], true, [.. entries, .. await AudioEntriesAsync(context, null, scope, cancellationToken).ConfigureAwait(false)]);
        }

        folderId = Text.Askable(folderId);
        var folder = await context.Folders.Within(scope)
            .AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == folderId, cancellationToken)
            .ConfigureAwait(false);
        if (folder is null)
        {
            return null;
        }

        var folders = await FolderEntriesAsync(context, folderId, scope, cancellationToken).ConfigureAwait(false);
        var audio = await AudioEntriesAsync(context, folderId, scope, cancellationToken).ConfigureAwait(false);
        var beside = FilesBeside(folder, audio.Select(entry => entry.Name).ToHashSet(StringComparer.Ordinal));
        return new FolderPage(
            folder.Id,
            folder.Name,
            folder.Path,
            CrumbsAbove(folder),
            beside is not null,
            [.. folders, .. audio.Concat(beside ?? []).OrderBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)]);
    }

    public async Task<FileRecord?> FindFileAsync(string songId, MusicScope scope, CancellationToken cancellationToken)
    {
        songId = Text.Askable(songId);
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var row = await context.FirstCopies(scope)
            .AsNoTracking()
            .SingleOrDefaultAsync(song => song.SongId == songId, cancellationToken)
            .ConfigureAwait(false);
        return row is null ? null : ToRecord(row);
    }

    private static FileRecord ToRecord(SongRow row)
    {
        var song = row.Song;
        return new FileRecord
        {
            Id = row.SongId,
            Title = song.Title,
            Artist = song.Artist,
            Album = song.Album,
            AlbumId = song.AlbumId,
            AlbumArtist = song.AlbumArtist,
            Disc = song.Disc,
            Track = song.Track,
            Genres = song.Genres,
            Codec = row.Codec,
            Format = FileFormat.Text(row.Codec, row.BitDepth, row.SamplingRate, row.BitRateKbps),
            BitDepth = row.BitDepth,
            SamplingRate = row.SamplingRate,
            Size = row.Size,
            Duration = song.Duration,
            FileName = LibraryPath.NameOf(row.Path),
            Path = row.Path,
            FolderId = row.FolderId,
            RecordingId = song.MusicBrainzId,
            HasCover = song.HasCover,
        };
    }

    private static async Task<List<FileEntry>> FolderEntriesAsync(
        LibraryDbContext context,
        string? parentId,
        MusicScope scope,
        CancellationToken cancellationToken)
    {
        var children = await context.Folders.Within(scope)
            .AsNoTracking()
            .Where(folder => folder.ParentId == parentId)
            .OrderBy(folder => folder.SortKey)
            .ThenBy(folder => folder.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var ids = children.Select(folder => folder.Id).ToArray();
        var albums = (await context.Albums.Within(scope)
            .Where(album => ids.Contains(album.FolderId!))
            .Select(album => new { album.FolderId, album.Id })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false)).GroupBy(album => album.FolderId!).ToDictionary(group => group.Key, group => group.First().Id);
        return [.. children.Select(folder => new FileEntry
        {
            Name = folder.Name,
            Kind = FileEntryKind.Folder,
            Id = folder.Id,
            Modified = folder.Added,
            AlbumId = albums.GetValueOrDefault(folder.Id),
        })];
    }

    /// <summary>The songs directly in a folder, once each by name; what the index holds of the file is what is shown.</summary>
    private static async Task<List<FileEntry>> AudioEntriesAsync(
        LibraryDbContext context,
        string? folderId,
        MusicScope scope,
        CancellationToken cancellationToken)
    {
        var rows = await context.Songs.Within(scope)
            .AsNoTracking()
            .Where(song => song.FolderId == folderId)
            .OrderBy(song => song.Path)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return [.. rows.Select(row =>
        {
            var song = row.Song;
            var isOtherPerformer = song.Artist is not null && Text.Fold(song.Artist) != Text.Fold(song.AlbumArtist ?? "");
            return new FileEntry
            {
                Name = LibraryPath.NameOf(row.Path),
                Kind = FileEntryKind.Audio,
                Id = row.SongId,
                Catalogue = FileKinds.Label(FileEntryKind.Audio, song.Title, isOtherPerformer ? song.Artist : null),
                Size = row.Size,
                Modified = row.Modified,
            };
        })];
    }

    /// <summary>
    /// The files in the folder the index does not hold as songs, read from disk: a booklet, a cover, a cue
    /// sheet. Null where the folder cannot be read, so the page says so rather than showing it empty.
    /// </summary>
    private List<FileEntry>? FilesBeside(FolderRow folder, HashSet<string> held)
    {
        var root = options.Roots.FirstOrDefault(each => each.Id == folder.RootId);
        if (root is null)
        {
            return null;
        }

        try
        {
            return [.. new DirectoryInfo(Path.Combine(root.Path, folder.Path)).EnumerateFiles()
                .Where(file => !file.Name.StartsWith('.') && !held.Contains(file.Name))
                .Select(file =>
                {
                    var kind = FileKinds.OfFileBeside(file.Name);
                    return new FileEntry
                    {
                        Name = file.Name,
                        Kind = kind,
                        Catalogue = FileKinds.Label(kind, null, null),
                        Size = file.Length,
                        Modified = new DateTimeOffset(file.LastWriteTimeUtc, TimeSpan.Zero),
                    };
                })];
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // An unmounted root is an ordinary state of a library; the page says the folder is not on disk.
            return null;
        }
    }

    /// <summary>Every folder above this one, from the top of its root down; their ids are made from their paths, as the scan makes them.</summary>
    private static List<FolderCrumb> CrumbsAbove(FolderRow folder)
    {
        var crumbs = new List<FolderCrumb>();
        for (var directory = LibraryPath.ParentOf(folder.Path); directory.Length > 0; directory = LibraryPath.ParentOf(directory))
        {
            crumbs.Insert(0, new FolderCrumb(IndexBuilder.FolderId(folder.RootId, directory), LibraryPath.NameOf(directory)));
        }

        return crumbs;
    }
}
