using Fonoteca.Library.Radio;

namespace Fonoteca.OpenSubsonic.Tests;

/// <summary>Two stations, one with a home page and a picture.</summary>
internal sealed class SampleRadio : IRadioStations
{
    public List<RadioStation> Stations { get; } =
    [
        new("ir-1", new("Dream", "http://radio.example/dream", "https://dream.example/"), "ir-1"),
        new("ir-2", new("Trance", "https://radio.example/trance", null)),
    ];

    public Task<IReadOnlyList<RadioStation>> GetAllAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<RadioStation>>(Stations.ToList());

    public Task AddAsync(RadioStationDetails details, CancellationToken cancellationToken)
    {
        Stations.Add(new($"ir-{Stations.Count + 1}", details));
        return Task.CompletedTask;
    }

    public Task<bool> UpdateAsync(string stationId, RadioStationDetails details, CancellationToken cancellationToken)
    {
        var at = Stations.FindIndex(station => station.Id == stationId);
        if (at >= 0)
        {
            Stations[at] = Stations[at] with { Details = details };
        }

        return Task.FromResult(at >= 0);
    }

    public Task<bool> DeleteAsync(string stationId, CancellationToken cancellationToken) =>
        Task.FromResult(Stations.RemoveAll(station => station.Id == stationId) > 0);
}
