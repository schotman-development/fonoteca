using Fonoteca.Library.Browsing;
using Fonoteca.Library.Index;
using Fonoteca.Library.Quality;
using Microsoft.EntityFrameworkCore;

namespace Fonoteca.Library.Catalogue;

/// <summary>Rows of albums and folders as list entries, with what each is made of read in a few queries for the whole page.</summary>
internal static class AlbumEntries
{
    public static async Task<IReadOnlyList<AlbumListEntry>> OfAlbumsAsync(
        this LibraryDbContext context,
        IReadOnlyList<AlbumRow> albums,
        MusicScope scope,
        CancellationToken cancellationToken)
    {
        if (albums.Count == 0)
        {
            return [];
        }

        var ids = albums.Select(album => album.Id).ToArray();
        var formats = await context.Songs.Within(scope)
            .Where(song => ids.Contains(song.AlbumId!))
            .FormatsAsync(cancellationToken)
            .ConfigureAwait(false);
        var texts = albums.Select(album => album.SearchText).Distinct().ToArray();
        var duplicated = (await context.Albums.Within(scope)
            .Where(album => texts.Contains(album.SearchText))
            .GroupBy(album => album.SearchText)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false)).ToHashSet();
        return [.. albums.Select(album => ToEntry(album, formats.GetValueOrDefault(album.Id), duplicated.Contains(album.SearchText)))];
    }

    public static async Task<IReadOnlyList<AlbumListEntry>> OfFoldersAsync(
        this LibraryDbContext context,
        IReadOnlyList<FolderRow> folders,
        MusicScope scope,
        CancellationToken cancellationToken)
    {
        if (folders.Count == 0)
        {
            return [];
        }

        var ids = folders.Select(folder => folder.Id).ToArray();
        var formats = await context.Songs.Within(scope)
            .Where(song => song.AlbumId == null && ids.Contains(song.FolderId!))
            .FormatsAsync(cancellationToken)
            .ConfigureAwait(false);
        return [.. folders.Select(folder => new AlbumListEntry
        {
            Id = folder.Id,
            IsFolder = true,
            Name = folder.Path,
            SongCount = formats.GetValueOrDefault(folder.Id)?.Files ?? 0,
            Added = folder.Added,
            HasCover = folder.HasCover,
            Format = formats.GetValueOrDefault(folder.Id)?.Text,
            Quality = formats.GetValueOrDefault(folder.Id)?.Quality,
            Statuses = [AlbumStatus.Unidentified],
        })];
    }

    private static AlbumListEntry ToEntry(AlbumRow row, AlbumFormatFacts? format, bool isDuplicate)
    {
        var summary = row.Summary;
        var statuses = new List<AlbumStatus>();
        if (isDuplicate)
        {
            statuses.Add(AlbumStatus.Duplicate);
        }

        if (format?.Quality == QualityClass.Lossy)
        {
            statuses.Add(AlbumStatus.Upgrade);
        }

        return new AlbumListEntry
        {
            Id = row.Id,
            IsFolder = false,
            Name = summary.Name,
            Artist = summary.Artist,
            ArtistId = summary.ArtistId,
            Year = summary.Year,
            SongCount = summary.SongCount,
            Added = summary.Added,
            HasCover = summary.HasCover,
            Format = format?.Text,
            Quality = format?.Quality,
            Statuses = statuses,
            MusicBrainzId = row.MusicBrainzId,
        };
    }
}
