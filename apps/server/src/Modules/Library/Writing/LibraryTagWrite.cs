using System.Globalization;
using Fonoteca.Kernel.Events;
using Fonoteca.Kernel.Facts;
using Fonoteca.Kernel.Jobs;
using Fonoteca.Library.Index;
using Fonoteca.Library.Quality;
using Fonoteca.Library.Scan;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Fonoteca.Library.Writing;

/// <summary>
/// The last step of the flow: what the library knows of a file and the file does not say is written into
/// it. The file's own tags are the worklist (a file already saying it is only read), so a run that was
/// stopped is simply run again. One folder at a time, one file at a time, and a file that cannot be
/// written is refused on its own; it never ends the run. With writes off the run records what it would
/// have written and moves nothing.
/// </summary>
internal sealed partial class LibraryTagWrite(
    LibraryOptions options,
    IDbContextFactory<LibraryDbContext> database,
    ISystemFacts system,
    FileWriteLock gate,
    JournalAnnouncer announcer,
    IEventLog log,
    ILogger<LibraryTagWrite> logger) : IJobSource, IPassRunner, IDisposable
{
    private const string PassName = "Write tags";
    private const string ByName = "write tags";

    private readonly PassRun _run = new(PassName);

    string IPassRunner.Pass => PassName;

    Task IPassRunner.RunAsync(CancellationToken cancellationToken) =>
        _run.Begin(RunAndReportAsync).WaitAsync(cancellationToken);

    public Task<IReadOnlyList<JobProgress>> GetProgressAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<JobProgress>>([_run.Progress()]);

    public Task<bool> CancelAsync(string pass, CancellationToken cancellationToken) =>
        Task.FromResult(_run.Cancel(pass));

    public void Dispose() => _run.Dispose();

    private async Task RunAndReportAsync(CancellationToken cancellationToken)
    {
        try
        {
            var isDryRun = !(await system.GetAsync(cancellationToken).ConfigureAwait(false)).FileWritesAllowed;
            var wanted = await FindWantedAsync(cancellationToken).ConfigureAwait(false);
            _run.SetTotal(wanted.Count);
            var changed = 0;
            foreach (var folder in wanted.GroupBy(file => file.FolderId))
            {
                changed += await WriteFolderAsync([.. folder], isDryRun, cancellationToken).ConfigureAwait(false);
            }

            _run.Finish();
            await TellAsync(changed, isDryRun, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            LogStopped(logger);
        }
#pragma warning disable CA1031 // Nobody waits for the pass, so this is where its failure surfaces.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            LogFailed(logger, exception);
        }
    }

    private Task TellAsync(int changed, bool isDryRun, CancellationToken cancellationToken)
    {
        var (_, refused) = _run.Counts();

        // A run with nothing to say adds no line: it would add one for every flow.
        return changed == 0 && refused == 0
            ? Task.CompletedTask
            : log.AppendAsync(
                new NewEvent(
                    "Library.WriteTags",
                    TagWriteSummary.Sentence(changed, refused, isDryRun),
                    new Dictionary<string, long> { ["files"] = changed, ["refused"] = refused }),
                cancellationToken);
    }

    /// <summary>
    /// Each analysed file once per song, in the order of its path. A figure counts for the file only as it
    /// was measured: a file that has changed since is not written until the analysis has seen it again.
    /// </summary>
    private async Task<List<Wanted>> FindWantedAsync(CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var rows = await (
            from song in context.Songs.AsNoTracking()
            join measured in context.Analysis.AsNoTracking() on song.Key equals measured.SongKey
            where measured.Size == song.Size && measured.Modified == song.Modified
                && (measured.IntegratedLufs != null || measured.PeakDb != null)
            orderby song.RootId, song.Path
            select new Wanted(song.Key, song.RootId, song.Path, song.SongId, song.FolderId, song.Size, song.Modified, measured.IntegratedLufs, measured.PeakDb))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return [.. rows.DistinctBy(row => row.SongId)];
    }

    /// <summary>The number of files changed, or that would have been.</summary>
    private async Task<int> WriteFolderAsync(List<Wanted> files, bool isDryRun, CancellationToken cancellationToken)
    {
        var plan = await PlanAsync(files, cancellationToken).ConfigureAwait(false);
        if (plan.IsEmpty)
        {
            return 0;
        }

        if (isDryRun)
        {
            var dry = Entry(files, isDryRun: true, $"ReplayGain would be written: {plan.Describe()}; writes are off, so nothing on disk changed", plan);
            var dryId = await RecordAsync(dry, cancellationToken).ConfigureAwait(false);
            await announcer.AnnounceAsync(dry, dryId, cancellationToken).ConfigureAwait(false);
            plan.Files.ToList().ForEach(_ => _run.CountDone());
            return plan.Files.Count;
        }

        using var held = await gate.TakeAsync(cancellationToken).ConfigureAwait(false);

        // Recorded before the first file changes, so a crash over-records: undoing a file never written is a no-op.
        var entry = Entry(files, isDryRun: false, $"ReplayGain written: {plan.Describe()}", plan);
        long? entryId = await RecordAsync(entry, cancellationToken).ConfigureAwait(false);
        var byId = files.ToDictionary(file => file.SongId);
        var written = new List<FilePlan>();
        foreach (var file in plan.Files)
        {
            if (await TryWriteAsync(byId[file.SongId], file, cancellationToken).ConfigureAwait(false))
            {
                written.Add(file);
            }
        }

        if (written.Count < plan.Files.Count)
        {
            await DiscardAsync(entryId.Value, cancellationToken).ConfigureAwait(false);
            var kept = plan with { Files = written };
            entry = Entry(files, isDryRun: false, $"ReplayGain written: {kept.Describe()}", kept);
            entryId = written.Count == 0 ? null : await RecordAsync(entry, cancellationToken).ConfigureAwait(false);
        }

        if (entryId is { } recorded)
        {
            await announcer.AnnounceAsync(entry, recorded, cancellationToken).ConfigureAwait(false);
        }

        return written.Count;
    }

    private async Task<TagPlan> PlanAsync(List<Wanted> files, CancellationToken cancellationToken)
    {
        var read = await Task.Run(
            () => files.Select(file =>
            {
                try
                {
                    return (file.SongId, file.Path, Current: (TagSet?)AtlTags.Read(FullPath(file)), Edit: ReplayGainRule.Edit(file.IntegratedLufs, file.PeakDb));
                }
                catch (Exception exception) when (exception is TagWriteRefusedException or IOException or UnauthorizedAccessException)
                {
                    LogUnreadable(logger, file.Path, exception);
                    _run.CountFlagged();
                    return (file.SongId, file.Path, Current: null, Edit: TagSet.Empty);
                }
            }).ToList(),
            cancellationToken).ConfigureAwait(false);
        return TagPlanner.Plan(read.Where(each => each.Current is not null).Select(each => (each.SongId, each.Path, each.Current!, each.Edit)));
    }

    /// <summary>
    /// The file first, then its row with the size and time the write left: a row saying otherwise would have
    /// the next scan read the file as modified and the analysis measure it again. A file the index does
    /// not hold as it is on disk is left alone; the scan is behind and will catch up.
    /// </summary>
    private async Task<bool> TryWriteAsync(Wanted file, FilePlan plan, CancellationToken cancellationToken)
    {
        var path = FullPath(file);
        try
        {
            if (!IsAsIndexed(path, file))
            {
                return false;
            }

            await Task.Run(() => AtlTags.Write(path, plan.Changes), cancellationToken).ConfigureAwait(false);
            await SaveNewStateAsync(file, path, cancellationToken).ConfigureAwait(false);
            _run.CountDone();
            return true;
        }
        catch (Exception exception) when (exception is TagWriteRefusedException or IOException or UnauthorizedAccessException)
        {
            LogRefused(logger, file.Path, exception);
            _run.CountFlagged();
            return false;
        }
    }

    private static bool IsAsIndexed(string path, Wanted file)
    {
        var info = new FileInfo(path);
        return info.Exists && info.Length == file.Size && FileWalker.ToStored(info.LastWriteTimeUtc) == file.Modified;
    }

    private async Task SaveNewStateAsync(Wanted file, string path, CancellationToken cancellationToken)
    {
        var info = new FileInfo(path);
        var size = info.Length;
        var modified = FileWalker.ToStored(info.LastWriteTimeUtc);
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var transaction = await context.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await using var _ = transaction.ConfigureAwait(false);
        await context.Songs.Where(row => row.Key == file.Key)
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.Size, size).SetProperty(row => row.Modified, modified), cancellationToken)
            .ConfigureAwait(false);

        // The audio is what these answers are about, and a tag write leaves it as it was.
        await context.Analysis.Where(row => row.SongKey == file.Key)
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.Size, size).SetProperty(row => row.Modified, modified), cancellationToken)
            .ConfigureAwait(false);
        await context.Integrity.Where(row => row.SongKey == file.Key && row.Size == file.Size && row.Modified == file.Modified)
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.Size, size).SetProperty(row => row.Modified, modified), cancellationToken)
            .ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task<long> RecordAsync(JournalRow entry, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        return await context.AppendAsync(entry, cancellationToken).ConfigureAwait(false);
    }

    private async Task DiscardAsync(long entryId, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await context.Journal.Where(row => row.Id == entryId).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
    }

    private static JournalRow Entry(List<Wanted> files, bool isDryRun, string sentence, TagPlan plan) =>
        new()
        {
            AtUtc = DateTimeOffset.UtcNow,
            Kind = JournalKind.TagsWritten,
            By = ByName,
            IsDryRun = isDryRun,
            Sentence = sentence,
            FolderId = files[0].FolderId,
            SongIds = [.. plan.Files.Select(file => file.SongId)],
            Detail = new JournalDetail(files[0].RootId, null, null, plan.Files),
        };

    private string FullPath(Wanted file) =>
        System.IO.Path.Combine(options.Roots.Single(root => root.Id == file.RootId).Path, file.Path);

    private sealed record Wanted(
        string Key,
        int RootId,
        string Path,
        string SongId,
        string? FolderId,
        long Size,
        DateTimeOffset Modified,
        double? IntegratedLufs,
        double? PeakDb);

    [LoggerMessage(LogLevel.Information, "The write tags pass was stopped.")]
    private static partial void LogStopped(ILogger logger);

    [LoggerMessage(LogLevel.Error, "The write tags pass failed.")]
    private static partial void LogFailed(ILogger logger, Exception exception);

    [LoggerMessage(LogLevel.Warning, "The tags of {Path} cannot be read, so it was not written.")]
    private static partial void LogUnreadable(ILogger logger, string path, Exception exception);

    [LoggerMessage(LogLevel.Warning, "{Path} was refused and is as it was.")]
    private static partial void LogRefused(ILogger logger, string path, Exception exception);
}

/// <summary>What a write tags run did, in the sentence the activity log keeps.</summary>
internal static class TagWriteSummary
{
    public static string Sentence(long changed, long refused, bool isDryRun)
    {
        var files = changed.ToString("N0", CultureInfo.InvariantCulture);
        var head = isDryRun ? $"Writes are off: {files} files would be written" : $"Wrote tags to {files} files";
        return refused == 0 ? head : $"{head}, {refused.ToString("N0", CultureInfo.InvariantCulture)} refused";
    }
}
