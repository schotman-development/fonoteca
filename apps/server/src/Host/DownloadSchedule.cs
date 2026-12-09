using Fonoteca.Acquisition.Download;

namespace Fonoteca.Host;

/// <summary>Carries out downloads for as long as the host runs.</summary>
internal sealed class DownloadSchedule(IDownloadRun run) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken) => run.RunAsync(stoppingToken);
}
