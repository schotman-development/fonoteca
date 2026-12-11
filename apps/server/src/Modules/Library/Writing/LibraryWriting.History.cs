using Fonoteca.Kernel.Events;
using Fonoteca.Library.Browsing;
using Fonoteca.Library.Index;
using Fonoteca.Library.Organise;
using Microsoft.EntityFrameworkCore;

namespace Fonoteca.Library.Writing;

internal sealed partial class LibraryWriting
{
    public async Task<IReadOnlyList<HistoryEntry>?> GetHistoryAsync(string albumId, MusicScope scope, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        if (await EntriesOfAlbumAsync(context, albumId, scope, cancellationToken).ConfigureAwait(false) is not { } entries)
        {
            return null;
        }

        return [.. entries.Select(entry => new HistoryEntry(entry.Id, entry.AtUtc, entry.Kind, entry.Sentence, entry.By, entry.IsDryRun, entry.UndoneUtc is not null))];
    }

    public async Task<UndoResult?> UndoAsync(string albumId, long entryId, MusicScope scope, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        if (await EntriesOfAlbumAsync(context, albumId, scope, cancellationToken).ConfigureAwait(false) is not { } entries
            || entries.All(entry => entry.Id != entryId))
        {
            return null;
        }

        using var held = await gate.TakeAsync(cancellationToken).ConfigureAwait(false);
        var undone = new List<long>();
        var relocations = new List<(string Moved, string Back)>();
        UndoStop? stopped = null;
        foreach (var entry in entries.Where(entry => entry.Id >= entryId && entry.UndoneUtc is null))
        {
            if (!entry.IsDryRun && await TryRevertAsync(entry, relocations, cancellationToken).ConfigureAwait(false) is { } reason)
            {
                stopped = new UndoStop(entry.Id, reason);
                break;
            }

            if (entry is { Kind: JournalKind.Renamed, IsDryRun: false })
            {
                relocations.Add((entry.Detail.To!, entry.Detail.From!));
            }

            await context.Journal.Where(row => row.Id == entry.Id)
                .ExecuteUpdateAsync(set => set.SetProperty(row => row.UndoneUtc, DateTimeOffset.UtcNow), cancellationToken)
                .ConfigureAwait(false);
            undone.Add(entry.Id);
        }

        if (undone.Count > 0)
        {
            await scan.StartAsync(cancellationToken).ConfigureAwait(false);
        }

        return new UndoResult(undone, stopped);
    }

    string IEventUndo.Source => JournalAnnouncer.Source;

    /// <summary>
    /// Steps back the journal entry an event names, which is the entry and every later one of its album:
    /// the event is undone only where its own entry was.
    /// </summary>
    public async Task<UndoAnswer> UndoAsync(LibraryEvent libraryEvent, CancellationToken cancellationToken)
    {
        if (libraryEvent.FollowUp?.TargetIds is not [var target] || !long.TryParse(target, System.Globalization.CultureInfo.InvariantCulture, out var entryId))
        {
            return new UndoAnswer(UndoOutcome.Refused, "The event does not name a change");
        }

        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        if (await context.Journal.AsNoTracking().SingleOrDefaultAsync(row => row.Id == entryId, cancellationToken).ConfigureAwait(false) is not { } entry)
        {
            return new UndoAnswer(UndoOutcome.Refused, "The change is no longer in the history");
        }

        if (entry.UndoneUtc is not null)
        {
            return new UndoAnswer(UndoOutcome.AlreadyUndone);
        }

        if (await announcer.FindAlbumIdAsync(entry, cancellationToken).ConfigureAwait(false) is not { } albumId)
        {
            return new UndoAnswer(UndoOutcome.Refused, "The album the change was made to is no longer in the library");
        }

        var result = await UndoAsync(albumId, entryId, MusicScope.Everything, cancellationToken).ConfigureAwait(false);
        return result is null || !result.Undone.Contains(entryId)
            ? new UndoAnswer(UndoOutcome.Refused, result?.Stopped?.Reason ?? "The change could not be stepped back")
            : new UndoAnswer(UndoOutcome.Undone);
    }

    /// <summary>What the album's files went through, newest first. Null where the scope holds no such album.</summary>
    private static async Task<List<JournalRow>?> EntriesOfAlbumAsync(
        LibraryDbContext context,
        string albumId,
        MusicScope scope,
        CancellationToken cancellationToken)
    {
        albumId = Text.Askable(albumId);
        var album = await context.Albums.Within(scope).AsNoTracking()
            .Select(row => new { row.Id, row.FolderId })
            .SingleOrDefaultAsync(row => row.Id == albumId, cancellationToken)
            .ConfigureAwait(false);
        if (album is null)
        {
            return null;
        }

        var songIds = await context.Songs.Within(scope).AsNoTracking()
            .Where(song => song.AlbumId == albumId)
            .Select(song => song.SongId)
            .Distinct()
            .ToArrayAsync(cancellationToken)
            .ConfigureAwait(false);
        return await context.Journal.AsNoTracking().About(songIds, album.FolderId).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Steps one change back; the reason it could not, or null where it did.</summary>
    private async Task<string?> TryRevertAsync(
        JournalRow entry,
        List<(string Moved, string Back)> relocations,
        CancellationToken cancellationToken)
    {
        try
        {
            return entry.Kind switch
            {
                JournalKind.TagsWritten => await RevertTagsAsync(entry.Detail, relocations, cancellationToken).ConfigureAwait(false),
                JournalKind.Uploaded => RevertMove(
                    Place(entry.Detail.RootId, entry.Detail.To!),
                    TrashFolder.PlaceFor(options, System.IO.Path.GetFileName(entry.Detail.To!))),
                JournalKind.Renamed => RevertMove(Place(entry.Detail.RootId, entry.Detail.To!), Place(entry.Detail.RootId, entry.Detail.From!)),
                _ => RevertMove(entry.Detail.To!, Place(entry.Detail.RootId, entry.Detail.From!)),
            };
        }
        catch (Exception exception) when (exception is TagWriteRefusedException or IOException or UnauthorizedAccessException or InvalidOperationException or FileManagerRefusedException)
        {
            return exception.Message;
        }
    }

    /// <summary>
    /// Each file is looked for where the change found it, followed through the moves undone so far (the index
    /// lags the disk until the scan), else where the index holds its song now.
    /// </summary>
    private async Task<string?> RevertTagsAsync(
        JournalDetail detail,
        List<(string Moved, string Back)> relocations,
        CancellationToken cancellationToken)
    {
        if (!(await system.GetAsync(cancellationToken).ConfigureAwait(false)).FileWritesAllowed)
        {
            return "File writes are off";
        }

        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        foreach (var file in detail.Tags!)
        {
            var songId = file.SongId;
            var recorded = relocations.Aggregate(file.Path, (path, move) => Relocated(path, move.Moved, move.Back));
            var path = DiskMoves.Exists(FullPath(detail.RootId, recorded))
                ? FullPath(detail.RootId, recorded)
                : await context.Songs.AsNoTracking().Where(song => song.SongId == songId).OrderBy(song => song.RootId).ThenBy(song => song.Path)
                    .Select(song => FullPath(song.RootId, song.Path))
                    .FirstOrDefaultAsync(cancellationToken)
                    .ConfigureAwait(false);
            if (path is null || !File.Exists(path))
            {
                return $"{System.IO.Path.GetFileName(file.Path)} is no longer in the library";
            }

            var before = new TagSet(file.Changes.ToDictionary(change => change.Field, change => change.From));
            var restore = TagPlanner.Plan([(songId, path, await Task.Run(() => AtlTags.Read(path), cancellationToken).ConfigureAwait(false), before)]).Files;
            if (restore is [var needed])
            {
                await Task.Run(() => AtlTags.Write(path, needed.Changes), cancellationToken).ConfigureAwait(false);
            }
        }

        return null;
    }

    private static string Relocated(string path, string moved, string back) =>
        path == moved ? back : path.StartsWith(moved + "/", StringComparison.Ordinal) ? back + path[moved.Length..] : path;

    /// <summary>Puts a moved thing back: it is where the change left it, and nothing is at the other end.</summary>
    private static string? RevertMove(string current, string back)
    {
        if (!DiskMoves.Exists(current))
        {
            return $"{System.IO.Path.GetFileName(current)} is no longer where it was put";
        }

        if (DiskMoves.Exists(back))
        {
            return $"{System.IO.Path.GetFileName(back)} is taken by something else";
        }

        DiskMoves.Move(current, back);
        return null;
    }

    private string Place(int rootId, string relative) =>
        DiskMoves.Resolve(options.Roots.Single(root => root.Id == rootId).Path, relative)
            ?? throw new InvalidOperationException("The path leads out of the library or through a link");
}
