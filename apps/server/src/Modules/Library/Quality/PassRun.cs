using Fonoteca.Kernel.Jobs;

namespace Fonoteca.Library.Quality;

/// <summary>
/// One pass's run state: whether it runs, how far, and how to stop it. A pass over the whole library
/// takes hours, so what it reports and how it is cancelled is the same for every one of them.
/// </summary>
internal sealed class PassRun(string pass) : IDisposable
{
    private readonly CancellationTokenSource _stopping = new();
    private readonly Lock _lock = new();
    private Task _run = Task.CompletedTask;
    private CancellationTokenSource _runStop = new();
    private DateTimeOffset? _started;
    private DateTimeOffset? _finished;
    private long _done;
    private long _total;
    private long _flagged;
    private int _isDisposed;

    public string Pass { get; } = pass;

    /// <summary>The run that is under way, begun with <paramref name="work"/> where there was none.</summary>
    public Task Begin(Func<CancellationToken, Task> work)
    {
        lock (_lock)
        {
            if (_run.IsCompleted)
            {
                _started = DateTimeOffset.UtcNow;
                _finished = null;
                _done = 0;
                _total = 0;
                _flagged = 0;
                _runStop = CancellationTokenSource.CreateLinkedTokenSource(_stopping.Token);
                var stop = _runStop.Token;
                _run = Task.Run(() => work(stop));
            }

            return _run;
        }
    }

    public void SetTotal(long total)
    {
        lock (_lock)
        {
            _total = total;
        }
    }

    public void CountDone() => Interlocked.Increment(ref _done);

    /// <summary>A file the pass found something to flag in, such as a damaged or a clipped one.</summary>
    public void CountFlagged() => Interlocked.Increment(ref _flagged);

    /// <summary>Marks the run as having reached its end; a stopped or failed run never calls it.</summary>
    public void Finish()
    {
        lock (_lock)
        {
            _finished = DateTimeOffset.UtcNow;
        }
    }

    /// <summary>What the run did so far: files handled and files flagged.</summary>
    public (long Done, long Flagged) Counts()
    {
        lock (_lock)
        {
            return (_done, _flagged);
        }
    }

    public JobProgress Progress()
    {
        lock (_lock)
        {
            var state = !_run.IsCompleted ? JobState.Running : _finished is null ? JobState.Idle : JobState.Finished;
            return new JobProgress(Pass, state, _started, _finished, _done, _total, CanCancel: state == JobState.Running);
        }
    }

    public bool Cancel(string asked)
    {
        lock (_lock)
        {
            if (asked != Pass || _run.IsCompleted)
            {
                return false;
            }

            _runStop.Cancel();
            return true;
        }
    }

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
}
