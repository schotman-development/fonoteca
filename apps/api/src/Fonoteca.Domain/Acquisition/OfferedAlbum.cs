using Fonoteca.Domain.Catalogue;

namespace Fonoteca.Domain.Acquisition;

/// <summary>
/// An album a download provider offers, in the one shape the rest of acquisition
/// reads — filing, replacement and the endpoints know nothing of any shop.
/// </summary>
/// <remarks>
/// What a provider states here is a claim. Whether it is believed is the
/// provider's <c>DescribesAlbums</c>: a shop's barcode and credits are filed as
/// the catalogue's; a video site's title is only a folder name.
/// </remarks>
/// <param name="ProviderId">Which provider said so; with <paramref name="Id"/>, the provenance.</param>
/// <param name="Barcode">The one key a provider-sourced release has (ADR 0011), or null.</param>
public sealed record OfferedAlbum(
    string ProviderId,
    string Id,
    string Title,
    string? Artist,
    IReadOnlyList<string> Artists,
    string? ReleaseDate,
    string? ReleaseType,
    string? Label,
    string? Barcode,
    int TrackCount,
    int DiscCount,
    string? CoverUrl,
    OfferedQuality Quality,
    IReadOnlyList<OfferedTrack> Tracks)
{
    /// <summary>Tracks the provider will serve.</summary>
    public int AvailableTracks => Tracks.Count(track => track.Available);
}

/// <param name="Id">The provider's own id, opaque here.</param>
public sealed record OfferedTrack(
    string Id,
    int Disc,
    int Position,
    string Title,
    string? Performer,
    string? Performers,
    string? Composer,
    string? Isrc,
    TimeSpan? Duration,
    bool Available);

/// <summary>What a provider says it serves: a ceiling, never a measurement.</summary>
public sealed record OfferedQuality(
    bool Lossless,
    int? BitDepth = null,
    double? SampleRateHz = null,
    string? Codec = null,
    int? BitrateKbps = null)
{
    /// <summary>
    /// The <see cref="AudioQuality"/> a replacement is compared with before
    /// anything is fetched.
    /// </summary>
    /// <remarks>
    /// A lossless claim with no figures is taken to be a CD, the least anyone
    /// sells as lossless; a lossy one with no bitrate is the lowest tier, so an
    /// unknown can never outrank a held file.
    /// </remarks>
    public AudioQuality ToAudioQuality() => new()
    {
        Codec = Codec ?? (Lossless ? "flac" : "unknown"),
        SampleRateHz = (int)Math.Round(SampleRateHz ?? 44_100),
        Channels = 2,
        BitDepth = Lossless ? BitDepth ?? 16 : null,
        BitrateBps = Lossless ? 0 : (BitrateKbps ?? 0) * 1000L,
        IsLossless = Lossless,
    };
}
