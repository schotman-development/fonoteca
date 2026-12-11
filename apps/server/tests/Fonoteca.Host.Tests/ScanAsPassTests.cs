using Fonoteca.Library.Browsing;
using Fonoteca.Library.Scan;

namespace Fonoteca.Host.Tests;

public sealed class ScanAsPassTests
{
    private sealed class Scan : ILibraryScan
    {
        public int Asked { get; private set; }

        public bool Started { get; private set; }

        public Task<ScanState> GetStateAsync(MusicScope scope, CancellationToken cancellationToken) =>
            Task.FromResult(new ScanState(Started && ++Asked <= 2, 5));

        public Task StartAsync(CancellationToken cancellationToken)
        {
            Started = true;
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task TheStepStartsTheScanAndEndsOnlyWhenItHasEnded()
    {
        var scan = new Scan();

        await new ScanAsPass(scan).RunAsync(TestContext.Current.CancellationToken);

        Assert.True(scan.Started);
        Assert.Equal(3, scan.Asked);
    }
}
