using Fonoteca.Library.Scan;

namespace Fonoteca.Host;

/// <summary>Has the rest of the flow run when a scan ends, which keeps the library up to date by itself.</summary>
/// <remarks>
/// The flow is looked up when a scan ends, not taken at construction: the flow runs the scan, and the scan
/// is built with every <see cref="IScanFinished"/>, so holding the flow here made a ring that never finished
/// building and kept the host from listening.
/// </remarks>
internal sealed class FlowAfterScan(IServiceProvider services) : IScanFinished
{
    public Task ScanFinishedAsync(CancellationToken cancellationToken)
    {
        services.GetRequiredService<FlowRunner>().StartAfterScan();
        return Task.CompletedTask;
    }
}
