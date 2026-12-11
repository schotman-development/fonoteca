using Fonoteca.Library.Quality.Integrity;
using Fonoteca.Library.Scan;

namespace Fonoteca.Host;

/// <summary>Has the files a scan found or saw change decoded, so a damaged one reaches Needs you.</summary>
internal sealed class ProbeAfterScan(ILibraryIntegrity integrity) : IScanFinished
{
    public Task ScanFinishedAsync(CancellationToken cancellationToken)
    {
        integrity.Wake();
        return Task.CompletedTask;
    }
}
