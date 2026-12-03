using System.Collections.Concurrent;
using Fonoteca.Library.Radio;

namespace Fonoteca.Host;

/// <summary>Stations kept until the host stops, so a client can try them before Library writes any.</summary>
internal sealed class StandInRadioStations : IRadioStations
{
    private readonly ConcurrentDictionary<string, RadioStation> _stations = new();

    public Task<IReadOnlyList<RadioStation>> GetAllAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<RadioStation>>(
            _stations.Values.OrderBy(station => station.Details.Name, StringComparer.CurrentCultureIgnoreCase).ToList());

    public Task AddAsync(RadioStationDetails details, CancellationToken cancellationToken)
    {
        var id = $"ir-{Guid.CreateVersion7():n}";
        _stations[id] = new RadioStation(id, details);
        return Task.CompletedTask;
    }

    public Task<bool> UpdateAsync(string stationId, RadioStationDetails details, CancellationToken cancellationToken) =>
        Task.FromResult(
            _stations.TryGetValue(stationId, out var station)
            && _stations.TryUpdate(stationId, station with { Details = details }, station));

    public Task<bool> DeleteAsync(string stationId, CancellationToken cancellationToken) =>
        Task.FromResult(_stations.TryRemove(stationId, out _));
}
