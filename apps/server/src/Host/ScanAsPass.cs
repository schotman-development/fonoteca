using Fonoteca.Kernel.Jobs;
using Fonoteca.Library.Browsing;
using Fonoteca.Library.Scan;

namespace Fonoteca.Host;

/// <summary>
/// The scan as the flow's first step. It knows how many songs it has reached and not how many it
/// will, nor when it began, so it reports neither; and it cannot be cancelled.
/// </summary>
internal sealed class ScanAsPass(ILibraryScan scan) : IJobSource, IPassRunner
{
    private const string PassName = "Scan";
    private static readonly TimeSpan PollEvery = TimeSpan.FromMilliseconds(500);

    public string Pass => PassName;

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        await scan.StartAsync(cancellationToken).ConfigureAwait(false);
        while ((await scan.GetStateAsync(MusicScope.Everything, cancellationToken).ConfigureAwait(false)).IsScanning)
        {
            await Task.Delay(PollEvery, cancellationToken).ConfigureAwait(false);
        }
    }

    public async Task<IReadOnlyList<JobProgress>> GetProgressAsync(CancellationToken cancellationToken)
    {
        var state = await scan.GetStateAsync(MusicScope.Everything, cancellationToken).ConfigureAwait(false);
        return [state.IsScanning
            ? new JobProgress(PassName, JobState.Running, ItemsDone: state.SongCount)
            : new JobProgress(PassName, JobState.Idle)];
    }

    public Task<bool> CancelAsync(string pass, CancellationToken cancellationToken) => Task.FromResult(false);
}
