using Fonoteca.Library.Browsing;
using Fonoteca.Library.Index;
using Fonoteca.Library.Scan;
using Fonoteca.Library.Writing;
using Microsoft.EntityFrameworkCore;

namespace Fonoteca.Library.Organise;

/// <summary>
/// Moves, trashes and receives files in the library. The index rows of what goes to the trash are removed
/// at once; everything else is left to the scan this starts, since song ids are hashes of the audio and
/// follow a file wherever it goes, while folder and album ids are hashes of paths and the scan already
/// carries what is kept about an album that moved.
/// </summary>
internal sealed class FileManager(
    LibraryOptions options,
    IDbContextFactory<LibraryDbContext> database,
    ILibraryScan scan,
    FileWriteLock gate,
    JournalAnnouncer announcer) : IFileManager
{
    public async Task<ManagedChange?> RenameAsync(string folderId, string? name, string newName, string by, MusicScope scope, CancellationToken cancellationToken)
    {
        if (await FindFolderAsync(folderId, scope, cancellationToken).ConfigureAwait(false) is not { } folder)
        {
            return null;
        }

        var from = Target(folder, name);
        var to = LibraryPath.ParentOf(from).Length == 0 ? newName : LibraryPath.ParentOf(from) + "/" + newName;
        if (FileNames.Refusal(newName) is { } invalid)
        {
            throw new FileManagerRefusedException(ManageRefusal.InvalidName, invalid);
        }

        var fullFrom = Place(folder, from);
        if (!DiskMoves.Exists(fullFrom))
        {
            throw new FileManagerRefusedException(ManageRefusal.NotOnDisk, "There is no such file");
        }

        if (File.Exists(fullFrom) && !Path.GetExtension(newName).Equals(Path.GetExtension(fullFrom), StringComparison.OrdinalIgnoreCase))
        {
            throw new FileManagerRefusedException(ManageRefusal.InvalidName, "A file keeps its extension");
        }

        return await MoveAsync(folder, from, to, $"Renamed {LibraryPath.NameOf(from)} to {newName}", by, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Refuses, before anything is written, a filing whose place is already taken.</summary>
    internal async Task EnsureFreeAsync(string folderId, string toFolder, CancellationToken cancellationToken)
    {
        if (await FindFolderAsync(folderId, MusicScope.Everything, cancellationToken).ConfigureAwait(false) is { } folder
            && folder.Path != toFolder
            && DiskMoves.Exists(Place(folder, toFolder)))
        {
            throw new FileManagerRefusedException(ManageRefusal.Exists, $"{toFolder} is already there");
        }
    }

    /// <summary>A filed folder goes to where its album belongs, wherever under its root that is; the place must be free.</summary>
    internal async Task<ManagedChange?> FileFolderAsync(string folderId, string toFolder, string by, CancellationToken cancellationToken)
    {
        if (await FindFolderAsync(folderId, MusicScope.Everything, cancellationToken).ConfigureAwait(false) is not { } folder)
        {
            return null;
        }

        if (folder.Path == toFolder)
        {
            return null;
        }

        if (!DiskMoves.Exists(Place(folder, folder.Path)))
        {
            throw new FileManagerRefusedException(ManageRefusal.NotOnDisk, "The folder is not on disk");
        }

        return await MoveAsync(folder, folder.Path, toFolder, $"Filed: moved from {folder.Path} to {toFolder}", by, cancellationToken).ConfigureAwait(false);
    }

    private async Task<ManagedChange> MoveAsync(FolderRow folder, string from, string to, string sentence, string by, CancellationToken cancellationToken)
    {
        using var held = await gate.TakeAsync(cancellationToken).ConfigureAwait(false);
        Move(Place(folder, from), Place(folder, to));
        var entryId = await RecordAsync(folder, JournalKind.Renamed, by, sentence, from, to, cancellationToken).ConfigureAwait(false);
        await scan.StartAsync(cancellationToken).ConfigureAwait(false);
        return new ManagedChange(entryId, sentence, to);
    }

    public async Task<ManagedChange?> TrashAsync(string folderId, string? name, string by, MusicScope scope, CancellationToken cancellationToken)
    {
        if (await FindFolderAsync(folderId, scope, cancellationToken).ConfigureAwait(false) is not { } folder)
        {
            return null;
        }

        var from = Target(folder, name);
        var fullFrom = Place(folder, from);
        if (!DiskMoves.Exists(fullFrom))
        {
            throw new FileManagerRefusedException(ManageRefusal.NotOnDisk, "There is no such file");
        }

        using var held = await gate.TakeAsync(cancellationToken).ConfigureAwait(false);
        var trashed = TrashFolder.PlaceFor(options, LibraryPath.NameOf(from));
        Move(fullFrom, trashed);
        var sentence = $"Moved {LibraryPath.NameOf(from)} to the trash";
        var entryId = await RecordAsync(folder, JournalKind.Trashed, by, sentence, from, trashed, cancellationToken).ConfigureAwait(false);
        using (var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false))
        {
            var under = from + "/";
            await context.Songs
                .Where(song => song.RootId == folder.RootId && (song.Path == from || song.Path.StartsWith(under)))
                .ExecuteDeleteAsync(cancellationToken)
                .ConfigureAwait(false);
        }

        await scan.StartAsync(cancellationToken).ConfigureAwait(false);
        return new ManagedChange(entryId, sentence, null);
    }

    public async Task<ManagedChange?> UploadAsync(string folderId, string name, Stream body, long? expectedLength, string by, MusicScope scope, CancellationToken cancellationToken)
    {
        if (await FindFolderAsync(folderId, scope, cancellationToken).ConfigureAwait(false) is not { } folder)
        {
            return null;
        }

        var sanitised = FileNames.Sanitised(name);
        var to = folder.Path + "/" + sanitised;
        var full = Place(folder, to);
        var directory = Path.GetDirectoryName(full)!;
        if (!Directory.Exists(directory))
        {
            throw new FileManagerRefusedException(ManageRefusal.NotOnDisk, "The folder is not on disk");
        }

        if (DiskMoves.Exists(full))
        {
            throw new FileManagerRefusedException(ManageRefusal.Exists, "A file of that name is already there");
        }

        var staged = Path.Combine(directory, $".fonoteca-upload-{Guid.NewGuid():N}.part");
        try
        {
            var file = new FileStream(staged, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true);
            await using (file.ConfigureAwait(false))
            {
                await body.CopyToAsync(file, cancellationToken).ConfigureAwait(false);
            }

            if (expectedLength is { } expected && new FileInfo(staged).Length != expected)
            {
                throw new FileManagerRefusedException(ManageRefusal.Failed, "The file did not arrive whole");
            }

            using var held = await gate.TakeAsync(cancellationToken).ConfigureAwait(false);
            Move(staged, full);
        }
        finally
        {
            File.Delete(staged);
        }

        var sentence = $"Uploaded {sanitised}";
        var entryId = await RecordAsync(folder, JournalKind.Uploaded, by, sentence, null, to, cancellationToken).ConfigureAwait(false);
        await scan.StartAsync(cancellationToken).ConfigureAwait(false);
        return new ManagedChange(entryId, sentence, to);
    }

    private static string Target(FolderRow folder, string? name)
    {
        if (name is not null && FileNames.Refusal(name) is { } invalid)
        {
            throw new FileManagerRefusedException(ManageRefusal.InvalidName, invalid);
        }

        return name is null ? folder.Path : folder.Path + "/" + name;
    }

    private async Task<FolderRow?> FindFolderAsync(string folderId, MusicScope scope, CancellationToken cancellationToken)
    {
        folderId = Text.Askable(folderId);
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        return await context.Folders.Within(scope).AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == folderId, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>The place on disk of a path under the folder's root, refused where it leads out of the root.</summary>
    private string Place(FolderRow folder, string relative) =>
        DiskMoves.Resolve(options.Roots.Single(root => root.Id == folder.RootId).Path, relative)
            ?? throw new FileManagerRefusedException(ManageRefusal.Linked, "The path leads out of the library or through a link");

    private static void Move(string from, string to)
    {
        try
        {
            DiskMoves.Move(from, to);
        }
        catch (IOException exception)
        {
            throw new FileManagerRefusedException(
                Directory.Exists(to) || File.Exists(to) ? ManageRefusal.Exists : ManageRefusal.Failed,
                exception.Message);
        }
    }

    private async Task<long> RecordAsync(
        FolderRow folder,
        JournalKind kind,
        string by,
        string sentence,
        string? from,
        string to,
        CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var moved = from ?? to;
        var under = moved + "/";
        var songIds = from is null
            ? []
            : await context.Songs.AsNoTracking()
                .Where(song => song.RootId == folder.RootId && (song.Path == moved || song.Path.StartsWith(under)))
                .Select(song => song.SongId)
                .Distinct()
                .ToArrayAsync(cancellationToken)
                .ConfigureAwait(false);
        var entry = new JournalRow
        {
            AtUtc = DateTimeOffset.UtcNow,
            Kind = kind,
            By = by,
            IsDryRun = false,
            Sentence = sentence,
            FolderId = folder.Id,
            SongIds = songIds,
            Detail = new JournalDetail(folder.RootId, from, to, null),
        };
        var entryId = await context.AppendAsync(entry, cancellationToken).ConfigureAwait(false);
        await announcer.AnnounceAsync(entry, entryId, cancellationToken).ConfigureAwait(false);
        return entryId;
    }
}
