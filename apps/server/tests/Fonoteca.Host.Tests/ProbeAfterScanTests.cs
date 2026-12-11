using Fonoteca.Library.Quality.Integrity;

namespace Fonoteca.Host.Tests;

public sealed class ProbeAfterScanTests
{
    private sealed class Integrity : ILibraryIntegrity
    {
        public int Wakes { get; private set; }

        public void Wake() => Wakes++;
    }

    [Fact]
    public async Task AFinishedScanStartsTheProbePass()
    {
        var integrity = new Integrity();

        await new ProbeAfterScan(integrity).ScanFinishedAsync(TestContext.Current.CancellationToken);

        Assert.Equal(1, integrity.Wakes);
    }
}
