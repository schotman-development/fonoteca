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

    private readonly CancellationTokenSource _stopping = new();
    private readonly Lock _lock = new();
    private Task _run = Task.CompletedTask;
    private CancellationTokenSource _runStop = new();
    private DateTimeOffset? _started;
    private DateTimeOffset? _finished;
    private long _done;
    private long _total;
    private long _damaged;
    private int _isDisposed;

    public void Wake() => RunAsync();

    string IPassRunner.Pass => PassName;

    Task IPassRunner.RunAsync(CancellationToken cancellationToken) => RunAsync().WaitAsync(cancellationToken);

    /// <summary>The run that is under way, begun here where there was none.</summary>
    internal Task RunAsync()
    {
        lock (_lock)
        {
            if (_run.IsCompleted)
            {
                _started = DateTimeOffset.UtcNow;
                _finished = null;
                _done = 0;
                _total = 0;
                _damaged = 0;
                _runStop = CancellationTokenSource.CreateLinkedTokenSource(_stopping.Token);
                var stop = _runStop.Token;
                _run = Task.Run(() => RunAndReportAsync(stop));
            }

            return _run;
        }
    }

    public Task<IReadOnlyList<JobProgress>> GetProgressAsync(CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            var state = !_run.IsCompleted ? JobState.Running : _finished is null ? JobState.Idle : JobState.Finished;
            return Task.FromResult<IReadOnlyList<JobProgress>>(
                [new(PassName, state, _started, _finished, _done, _total, CanCancel: state == JobState.Running)]);
        }
    }

    public Task<bool> CancelAsync(string pass, CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            if (pass != PassName || _run.IsCompleted)
            {
                return Task.FromResult(false);
            }

            _runStop.Cancel();
            return Task.FromResult(true);
        }
    }

    /// <summary>The container disposes an instance once for each service it is registered as.</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _isDisposed, 1) == 1)
        {
            return;
        }

        _stopping.Cancel();
        _stopping.Dispose();
        _runStop.Dispose();
    }

    private async Task RunAndReportAsync(CancellationToken cancellationToken)
    {
        try
        {
            await CheckPendingAsync(cancellationToken).ConfigureAwait(false);
            lock (_lock)
            {
                _finished = DateTimeOffset.UtcNow;
            }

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
        long checkedFiles;
        long damaged;
        lock (_lock)
        {
            checkedFiles = _done;
            damaged = _damaged;
        }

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
        lock (_lock)
        {
            _total = pending.Count;
        }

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
                Interlocked.Increment(ref _done);
                if (damage is not null)
                {
                    Interlocked.Increment(ref _damaged);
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
