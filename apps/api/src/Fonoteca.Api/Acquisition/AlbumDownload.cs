using System.Text.Json.Serialization;
using Fonoteca.Domain.Acquisition;

namespace Fonoteca.Api.Acquisition;

/// <summary>What one album's download did.</summary>
/// <param name="Folder">Library-relative, so the answer does not print the server's paths.</param>
/// <param name="TrackCount">The provider's count of the album. More than <c>Tracks.Count</c> means the list was cut.</param>
public sealed record AlbumDownload(
    string ProviderId,
    string AlbumId,
    string Title,
    string? Artist,
    string Folder,
    int Downloaded,
    int TrackCount,
    DateTimeOffset FinishedUtc,
    IReadOnlyList<TrackDownload> Tracks);

public enum TrackOutcome
{
    /// <summary>Its bytes are on disk under <c>Path</c>.</summary>
    Downloaded,

    /// <summary>Already there, or the provider does not offer it. <c>Detail</c> says which.</summary>
    Skipped,

    /// <summary>The provider refused or the transfer broke. The album kept going.</summary>
    Failed,
}

/// <param name="Quality">What the provider said it served, where it said; the replacement decides on a measurement, not on this.</param>
public sealed record TrackDownload(
    string TrackId,
    int DiscNumber,
    int TrackNumber,
    string Title,
    [property: JsonConverter(typeof(JsonStringEnumConverter<TrackOutcome>))]
    TrackOutcome Outcome,
    string? Path,
    long? SizeBytes,
    OfferedQuality? Quality,
    string? Detail)
{
    internal static TrackDownload Skipped(OfferedTrack track, string why) =>
        new(track.Id, track.Disc, track.Position, track.Title, TrackOutcome.Skipped, null, null, null, why);

    internal static TrackDownload Failed(OfferedTrack track, string why) =>
        new(track.Id, track.Disc, track.Position, track.Title, TrackOutcome.Failed, null, null, null, why);
}
