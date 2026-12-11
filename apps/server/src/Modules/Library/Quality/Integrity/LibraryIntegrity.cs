using Fonoteca.Kernel.Events;
using Fonoteca.Kernel.Jobs;
using Fonoteca.Library.Index;
using Fonoteca.Library.Scan;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Fonoteca.Library.Quality.Integrity;

/// <summary>
/// One file is checked by one decode, kept in <c>Integrity</c> beside the size and time it was
/// decoded at. A file not on disk is left pending, not marked: an unmounted volume is not damage.
/// </summary>
internal sealed partial class LibraryIntegrity(
    LibraryOptions options,
    IDbContextFactory<LibraryDbContext> database,
    IEventLog log,
    ILogger<LibraryIntegrity> logger) : ILibraryIntegrity, IJobSource, IPassRunner, IDisposable
{
    private const string PassName = "Probe";
    private const int SaveEvery = 50;

    private readonly PassRun _run = new(PassName);

    public void Wake() => RunAsync();

    string IPassRunner.Pass => PassName;

    Task IPassRunner.RunAsync(CancellationToken cancellationToken) => RunAsync().WaitAsync(cancellationToken);

    /// <summary>The run that is under way, begun here where there was none.</summary>
    internal Task RunAsync() => _run.Begin(RunAndReportAsync);

    public Task<IReadOnlyList<JobProgress>> GetProgressAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<JobProgress>>([_run.Progress()]);

    public Task<bool> CancelAsync(string pass, CancellationToken cancellationToken) =>
        Task.FromResult(_run.Cancel(pass));

    /// <summary>The container disposes an instance once for each service it is registered as.</summary>
    public void Dispose() => _run.Dispose();

    private async Task RunAndReportAsync(CancellationToken cancellationToken)
    {
        try
        {
            await CheckPendingAsync(cancellationToken).ConfigureAwait(false);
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
        var (checkedFiles, damaged) = _run.Counts();

        // A run with nothing pending says nothing: it would add a line for every scan.
        return checkedFiles == 0
            ? Task.CompletedTask
            : log.AppendAsync(
                new NewEvent(
                    "Library.Probe",
                    ProbeSummary.Sentence(checkedFiles, damaged),
                    new Dictionary<string, long> { ["files"] = checkedFiles, ["damaged"] = damaged }),
                cancellationToken);
    }

    private async Task CheckPendingAsync(CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var songs = await context.Songs.AsNoTracking()
            .Select(song => new HeldFile(song.Key, song.RootId, song.Path, song.Size, song.Modified))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var before = await context.Integrity.AsNoTracking().ToDictionaryAsync(row => row.SongKey, cancellationToken).ConfigureAwait(false);
        var pending = songs.Where(song => IntegrityRule.IsStale(before.GetValueOrDefault(song.Key), song.Size, song.Modified)).ToList();
        _run.SetTotal(pending.Count);

        foreach (var batch in pending.Chunk(SaveEvery))
        {
            await CheckAsync(context, batch, cancellationToken).ConfigureAwait(false);
        }

        // Rows of songs the index no longer holds; never from an index that holds none, which may be an unmounted volume's.
        if (songs.Count > 0)
        {
            var held = songs.Select(song => song.Key).ToHashSet();
            foreach (var gone in before.Keys.Where(key => !held.Contains(key)).Chunk(1000))
            {
                await context.Integrity.Where(row => gone.Contains(row.SongKey)).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private async Task CheckAsync(LibraryDbContext context, HeldFile[] batch, CancellationToken cancellationToken)
    {
        var checks = new System.Collections.Concurrent.ConcurrentBag<IntegrityRow>();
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

                var damage = await Decoder.FindDamageAsync(options.FfmpegPath, path, token).ConfigureAwait(false);
                checks.Add(new IntegrityRow
                {
                    SongKey = file.Key,
                    Size = file.Size,
                    Modified = file.Modified,
                    IsDamaged = damage is not null,
                    Message = damage,
                    CheckedUtc = DateTimeOffset.UtcNow,
                });
                _run.CountDone();
                if (damage is not null)
                {
                    _run.CountFlagged();
                }
            }).ConfigureAwait(false);

        var keys = checks.Select(row => row.SongKey).ToArray();
        await context.Integrity.Where(row => keys.Contains(row.SongKey)).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        context.Integrity.AddRange(checks);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        context.ChangeTracker.Clear();
    }

    private sealed record HeldFile(string Key, int RootId, string Path, long Size, DateTimeOffset Modified);

    [LoggerMessage(LogLevel.Error, "The probe pass ended: ffmpeg did not start, so no file was checked or marked.")]
    private static partial void LogProgramMissing(ILogger logger, Exception exception);

    [LoggerMessage(LogLevel.Information, "The probe pass was stopped.")]
    private static partial void LogStopped(ILogger logger);

    [LoggerMessage(LogLevel.Error, "The probe pass failed.")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
