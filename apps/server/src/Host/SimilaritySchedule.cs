using Fonoteca.Similarity;

namespace Fonoteca.Host;

/// <summary>Listens to the songs without a vector, at start and after each scan.</summary>
internal sealed class SimilaritySchedule(ISonicListening listening) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        listening.Wake();
        return listening.RunAsync(stoppingToken);
    }
}
