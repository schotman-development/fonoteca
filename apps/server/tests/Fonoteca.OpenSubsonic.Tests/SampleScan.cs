using Fonoteca.Library.Browsing;
using Fonoteca.Library.Scan;

namespace Fonoteca.OpenSubsonic.Tests;

/// <summary>Two songs in the first folder and three in the second, scanned once it is started.</summary>
internal sealed class SampleScan : ILibraryScan
{
    public int Starts { get; private set; }

    public Task<ScanState> GetStateAsync(MusicScope scope, CancellationToken cancellationToken) =>
        Task.FromResult(new ScanState(Starts > 0, (scope.Holds(1) ? 2 : 0) + (scope.Holds(2) ? 3 : 0)));

    public Task StartAsync(CancellationToken cancellationToken)
    {
        Starts++;
        return Task.CompletedTask;
    }
}
