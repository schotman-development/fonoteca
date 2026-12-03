namespace Fonoteca.Library.Radio;

/// <summary>
/// The internet radio stations kept beside the music. They lie in no music root, so everybody has
/// the same ones and no <c>MusicScope</c> applies.
/// </summary>
public interface IRadioStations
{
    /// <summary>In the order a person should see them.</summary>
    Task<IReadOnlyList<RadioStation>> GetAllAsync(CancellationToken cancellationToken);

    Task AddAsync(RadioStationDetails details, CancellationToken cancellationToken);

    /// <summary>Replaces everything stated of a station. False where there is none of this id.</summary>
    Task<bool> UpdateAsync(string stationId, RadioStationDetails details, CancellationToken cancellationToken);

    /// <summary>False where there is none of this id.</summary>
    Task<bool> DeleteAsync(string stationId, CancellationToken cancellationToken);
}

/// <summary>What a person states of a station. The URLs are absolute http or https ones.</summary>
public sealed record RadioStationDetails(string Name, string StreamUrl, string? HomePageUrl);

/// <summary><see cref="CoverId"/> is set where <c>IMediaFiles</c> has a picture for the station.</summary>
public sealed record RadioStation(string Id, RadioStationDetails Details, string? CoverId = null);
