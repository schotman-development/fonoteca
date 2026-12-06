using Fonoteca.Listening.ListenBrainz;

namespace Fonoteca.Host;

/// <summary>Keeps ListenBrainz up to date with the plays for as long as the server runs.</summary>
internal sealed class ListenBrainzSchedule(IListenBrainzRelay relay) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken) => relay.RunAsync(stoppingToken);
}
