using Fonoteca.Library.Scan;
using Fonoteca.Similarity;

namespace Fonoteca.Host;

/// <summary>Has the songs a scan found listened to.</summary>
internal sealed class ListenAfterScan(ISonicListening listening) : IScanFinished
{
    public Task ScanFinishedAsync(CancellationToken cancellationToken)
    {
        listening.Wake();
        return Task.CompletedTask;
    }
}
