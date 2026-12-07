using Fonoteca.Insights;

namespace Fonoteca.Host;

/// <summary>Asks again what other services said, once somebody wants what has grown old.</summary>
internal sealed class InsightsSchedule(IOutsideFactsRefresh refresh) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken) => refresh.RunAsync(stoppingToken);
}
