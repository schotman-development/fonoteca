using System.Collections.Concurrent;
using Fonoteca.Kernel.Events;
using Fonoteca.Kernel.Jobs;
using Fonoteca.Library.Index;
using Fonoteca.Library.Scan;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Fonoteca.Library.Quality.Analysis;

/// <summary>
/// One file is measured by one decode, kept in <c>Analysis</c> beside the size and time it was measured
/// at. A file not on disk is left pending, not marked: an unmounted volume is not a file with no answer.
/// </summary>
internal sealed partial class LibraryAnalysis(
    LibraryOptions options,
    IDbContextFactory<LibraryDbContext> database,
    IEventLog log,
    ILogger<LibraryAnalysis> logger) : IJobSource, IPassRunner, IDisposable
{
    private const string PassName = "Analyze";
    private const int SaveEvery = 50;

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
            await MeasurePendingAsync(cancellationToken).ConfigureAwait(false);
            _run.Finish();
            await TellAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (ProgramMissingException exception)
        {
            LogProgramMissing(logger, exception);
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

    private Task TellAsync(CancellationToken cancellationToken)
    {
        var (analysed, clipped) = _run.Counts();

        // A run with nothing pending says nothing: it would add a line for every flow.
        return analysed == 0
            ? Task.CompletedTask
            : log.AppendAsync(
                new NewEvent(
                    "Library.Analyze",
                    AnalysisSummary.Sentence(analysed, clipped),
                    new Dictionary<string, long> { ["files"] = analysed, ["clipped"] = clipped }),
                cancellationToken);
    }

    private async Task MeasurePendingAsync(CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var songs = await context.Songs.AsNoTracking()
            .Select(song => new HeldFile(song.Key, song.RootId, song.Path, song.Size, song.Modified))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var before = await context.Analysis.AsNoTracking().ToDictionaryAsync(row => row.SongKey, cancellationToken).ConfigureAwait(false);
        var pending = songs.Where(song => IsStale(before.GetValueOrDefault(song.Key), song)).ToList();
        _run.SetTotal(pending.Count);

        foreach (var batch in pending.Chunk(SaveEvery))
        {
            await MeasureAsync(context, batch, cancellationToken).ConfigureAwait(false);
        }

        // Rows of songs the index no longer holds; never from an index that holds none, which may be an unmounted volume's.
        if (songs.Count > 0)
        {
            var held = songs.Select(song => song.Key).ToHashSet();
            foreach (var gone in before.Keys.Where(key => !held.Contains(key)).Chunk(1000))
            {
                await context.Analysis.Where(row => gone.Contains(row.SongKey)).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
            }
        }
    }

    /// <summary>A measurement answers for the file as it was then; a file that has since changed is asked again.</summary>
    private static bool IsStale(AnalysisRow? measured, HeldFile song) =>
        measured is null || measured.Size != song.Size || measured.Modified != song.Modified;

    private async Task MeasureAsync(LibraryDbContext context, HeldFile[] batch, CancellationToken cancellationToken)
    {
        var rows = new ConcurrentBag<AnalysisRow>();
        await Parallel.ForEachAsync(
            batch,
            new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount, CancellationToken = cancellationToken },
            async (file, token) =>
            {
                var root = options.Roots.FirstOrDefault(each => each.Id == file.RootId);
                var path = root is null ? null : Path.Combine(root.Path, file.Path);
                if (path is null || !File.Exists(path))
                {
                    return;
                }

                var (exitCode, said) = await Ffmpeg.RunAsync(options.FfmpegPath, AnalysisRule.Arguments(path), token).ConfigureAwait(false);
                var measurement = AnalysisRule.Parse(exitCode, said);
                rows.Add(new AnalysisRow
                {
                    SongKey = file.Key,
                    Size = file.Size,
                    Modified = file.Modified,
                    IntegratedLufs = measurement?.IntegratedLufs,
                    PeakDb = measurement?.PeakDb,
                    BitDepth = measurement?.BitDepth,
                    MeasuredUtc = DateTimeOffset.UtcNow,
                });
                _run.CountDone();
                if (AnalysisRule.IsClipped(measurement?.PeakDb))
                {
                    _run.CountFlagged();
                }
            }).ConfigureAwait(false);

        var keys = rows.Select(row => row.SongKey).ToArray();
        await context.Analysis.Where(row => keys.Contains(row.SongKey)).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        context.Analysis.AddRange(rows);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        context.ChangeTracker.Clear();
    }

    private sealed record HeldFile(string Key, int RootId, string Path, long Size, DateTimeOffset Modified);

    [LoggerMessage(LogLevel.Error, "The analyse pass ended: ffmpeg did not start, so no file was measured or marked.")]
    private static partial void LogProgramMissing(ILogger logger, Exception exception);

    [LoggerMessage(LogLevel.Information, "The analyse pass was stopped.")]
    private static partial void LogStopped(ILogger logger);

    [LoggerMessage(LogLevel.Error, "The analyse pass failed.")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
