using Fonoteca.Library;
using Fonoteca.Library.Scan;

namespace Fonoteca.Host;

/// <summary>A scan at start, and another each interval where one is set.</summary>
internal sealed class ScanSchedule(ILibraryScan scan, LibraryOptions options) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await scan.StartAsync(stoppingToken).ConfigureAwait(false);
        if (options.ScanInterval is not { } interval)
        {
            return;
        }

        using var timer = new PeriodicTimer(interval);
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
        {
            await scan.StartAsync(stoppingToken).ConfigureAwait(false);
        }
    }
}
