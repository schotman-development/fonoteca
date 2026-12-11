using Fonoteca.Kernel.Events;
using Fonoteca.Kernel.Facts;
using Fonoteca.Library.Browsing;
using Fonoteca.Library.Index;
using Fonoteca.Library.Organise;
using Fonoteca.Library.Scan;
using Microsoft.EntityFrameworkCore;

namespace Fonoteca.Library.Writing;

internal sealed partial class LibraryWriting(
    FileManager files,
    LibraryOptions options,
    IDbContextFactory<LibraryDbContext> database,
    ISystemFacts system,
    ILibraryScan scan,
    FileWriteLock gate,
    JournalAnnouncer announcer) : ILibraryWriting, IFolderFiling, IEventUndo
{
    public async Task<TagPlan?> PlanFileAsync(string songId, TagSet edit, MusicScope scope, CancellationToken cancellationToken)
    {
        Refuse(edit);
        return await FindFileAsync(songId, scope, cancellationToken).ConfigureAwait(false) is { } row
            ? await PlanAsync([(row, edit)], cancellationToken).ConfigureAwait(false)
            : null;
    }

    public async Task<TagPlan?> PlanAlbumAsync(string albumId, AlbumEdit edit, MusicScope scope, CancellationToken cancellationToken) =>
        await EditsOfAlbumAsync(albumId, edit, scope, cancellationToken).ConfigureAwait(false) is { } edits
            ? await PlanAsync(edits, cancellationToken).ConfigureAwait(false)
            : null;

    public async Task<TagWriteResult?> WriteFileAsync(string songId, TagSet edit, string by, MusicScope scope, CancellationToken cancellationToken)
    {
        Refuse(edit);
        return await FindFileAsync(songId, scope, cancellationToken).ConfigureAwait(false) is { } row
            ? await WriteAsync([(row, edit)], by, cancellationToken).ConfigureAwait(false)
            : null;
    }

    public async Task<TagWriteResult?> WriteAlbumAsync(string albumId, AlbumEdit edit, string by, MusicScope scope, CancellationToken cancellationToken) =>
        await EditsOfAlbumAsync(albumId, edit, scope, cancellationToken).ConfigureAwait(false) is { } edits
            ? await WriteAsync(edits, by, cancellationToken).ConfigureAwait(false)
            : null;

    /// <summary>Plans, then writes what differs: serial, since each file is rendered whole beside itself.</summary>
    internal async Task<TagWriteResult> WriteAsync(
        IReadOnlyList<(SongRow Row, TagSet Edit)> edits,
        string by,
        CancellationToken cancellationToken)
    {
        var plan = await PlanAsync(edits, cancellationToken).ConfigureAwait(false);
        if (plan.IsEmpty)
        {
            return new TagWriteResult(WriteOutcome.NothingToDo, plan, [], null);
        }

        var folderId = edits.Select(each => each.Row.FolderId).Distinct().ToList() is [var only] ? only : null;
        if (!(await system.GetAsync(cancellationToken).ConfigureAwait(false)).FileWritesAllowed)
        {
            var dryEntry = Entry(by, true, $"Tags would be written: {plan.Describe()}; writes are off, so nothing on disk changed", folderId, plan, edits);
            var dry = await RecordAsync(dryEntry, cancellationToken).ConfigureAwait(false);
            await announcer.AnnounceAsync(dryEntry, dry, cancellationToken).ConfigureAwait(false);
            return new TagWriteResult(WriteOutcome.DryRun, plan, [], dry);
        }

        using var held = await gate.TakeAsync(cancellationToken).ConfigureAwait(false);

        // Recorded before the first file changes, so a crash over-records: undoing a file never written is a no-op.
        var entry = Entry(by, false, $"Tags written: {plan.Describe()}", folderId, plan, edits);
        long? entryId = await RecordAsync(entry, cancellationToken).ConfigureAwait(false);
        var pathOf = edits.ToDictionary(each => each.Row.SongId, each => FullPath(each.Row));
        var written = new List<FilePlan>();
        var refused = new List<FileRefusal>();
        foreach (var file in plan.Files)
        {
            try
            {
                await Task.Run(() => AtlTags.Write(pathOf[file.SongId], file.Changes), cancellationToken).ConfigureAwait(false);
                written.Add(file);
            }
            catch (Exception exception) when (exception is TagWriteRefusedException or IOException or UnauthorizedAccessException)
            {
                refused.Add(new FileRefusal(file.SongId, exception.Message));
            }
        }

        var result = plan with { Files = written };
        if (refused.Count > 0)
        {
            using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
            await context.Journal.Where(row => row.Id == entryId).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
            entry = Entry(by, false, $"Tags written: {result.Describe()}", folderId, result, edits);
            entryId = written.Count == 0 ? null : await RecordAsync(entry, cancellationToken).ConfigureAwait(false);
        }

        if (entryId is { } recorded)
        {
            await announcer.AnnounceAsync(entry, recorded, cancellationToken).ConfigureAwait(false);
        }

        if (written.Count > 0)
        {
            await scan.StartAsync(cancellationToken).ConfigureAwait(false);
        }

        return new TagWriteResult(written.Count > 0 ? WriteOutcome.Written : WriteOutcome.NothingToDo, result, refused, entryId);
    }

    internal async Task<TagPlan> PlanAsync(IReadOnlyList<(SongRow Row, TagSet Edit)> edits, CancellationToken cancellationToken)
    {
        var unreadable = new List<string>();
        var current = await Task.Run(
            () => edits.Select(each =>
            {
                try
                {
                    return (each.Row.SongId, Path: each.Row.Path, Current: (TagSet?)AtlTags.Read(FullPath(each.Row)), each.Edit);
                }
                catch (Exception exception) when (exception is TagWriteRefusedException or IOException or UnauthorizedAccessException)
                {
                    unreadable.Add(each.Row.SongId);
                    return (each.Row.SongId, each.Row.Path, null, each.Edit);
                }
            }).ToList(),
            cancellationToken).ConfigureAwait(false);
        return TagPlanner.Plan(current.Where(each => each.Current is not null).Select(each => (each.SongId, each.Path, each.Current!, each.Edit)))
            with
        { Unreadable = unreadable };
    }

    private static void Refuse(TagSet edit)
    {
        if (TagPlanner.Refusal(edit) is { } reason)
        {
            throw new TagEditRefusedException(reason);
        }
    }

    private async Task<SongRow?> FindFileAsync(string songId, MusicScope scope, CancellationToken cancellationToken)
    {
        songId = Text.Askable(songId);
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        return await context.FirstCopies(scope).AsNoTracking()
            .SingleOrDefaultAsync(song => song.SongId == songId, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>Each of the album's songs once, with the album's edit and its own laid over it.</summary>
    private async Task<IReadOnlyList<(SongRow Row, TagSet Edit)>?> EditsOfAlbumAsync(
        string albumId,
        AlbumEdit edit,
        MusicScope scope,
        CancellationToken cancellationToken)
    {
        foreach (var each in edit.Files.Values.Append(edit.Album))
        {
            Refuse(each);
        }

        albumId = Text.Askable(albumId);
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        if (!await context.Albums.Within(scope).AnyAsync(album => album.Id == albumId, cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        var songs = (await context.Songs.Within(scope).AsNoTracking()
            .Where(song => song.AlbumId == albumId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false))
            .OrderBy(song => song.Path, StringComparer.Ordinal)
            .DistinctBy(song => song.SongId)
            .ToList();
        var unknown = edit.Files.Keys.FirstOrDefault(id => songs.All(song => song.SongId != id));
        return unknown is null
            ? [.. songs.Select(song => (song, edit.Album.Over(edit.Files.GetValueOrDefault(song.SongId) ?? TagSet.Empty)))]
            : throw new TagEditRefusedException($"The album has no file {unknown}");
    }

    private string FullPath(SongRow row) => FullPath(row.RootId, row.Path);

    private string FullPath(int rootId, string path) =>
        Path.Combine(options.Roots.Single(root => root.Id == rootId).Path, path);

    private async Task<long> RecordAsync(JournalRow entry, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        return await context.AppendAsync(entry, cancellationToken).ConfigureAwait(false);
    }

    private static JournalRow Entry(
        string by,
        bool isDryRun,
        string sentence,
        string? folderId,
        TagPlan plan,
        IReadOnlyList<(SongRow Row, TagSet Edit)> edits) =>
        new()
        {
            AtUtc = DateTimeOffset.UtcNow,
            Kind = JournalKind.TagsWritten,
            By = by,
            IsDryRun = isDryRun,
            Sentence = sentence,
            FolderId = folderId,
            SongIds = [.. plan.Files.Select(file => file.SongId)],
            Detail = new JournalDetail(edits[0].Row.RootId, null, null, plan.Files),
        };
}
