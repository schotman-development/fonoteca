using Fonoteca.Sdk.Downloads;

namespace Fonoteca.Acquisition.Upgrade;

/// <summary>
/// When an offer is better than what is held, and which offer is the album. Pure: the library's
/// measure and the provider's claim go in, a yes or no comes out.
/// </summary>
internal static class UpgradeRule
{
    // The library's line between CD quality and hi-res, which a provider's claim is held to as well.
    private const int CdBitDepth = 16;
    private const double CdSampleRateHz = 44_100;

    /// <summary>A lossless claim beyond CD in depth or rate is hi-res; a depth not stated counts as CD's, as it does for held files.</summary>
    public static HeldTier TierOf(OfferedQuality offered) =>
        !offered.Lossless ? HeldTier.Lossy
        : offered.BitDepth > CdBitDepth || offered.SampleRateHz > CdSampleRateHz ? HeldTier.HiRes
        : HeldTier.CdQuality;

    /// <summary>
    /// Better in tier and never fewer tracks, since a replacement archives every held file: a copy with
    /// songs the shop's lacks would lose them. An unknown track count cannot be shown to be enough.
    /// </summary>
    public static bool IsUpgrade(HeldAlbum held, OfferedQuality offered, int? offeredTracks) =>
        TierOf(offered) > held.Tier && offeredTracks is { } tracks && tracks >= held.SongCount;

    /// <summary>Whether a shop's album is the held one: its artist and title alike but for case and accents.</summary>
    public static bool IsSameAlbum(string? heldArtist, string heldTitle, string? offeredArtist, string offeredTitle) =>
        heldArtist is not null
        && offeredArtist is not null
        && Names.Fold(heldArtist) == Names.Fold(offeredArtist)
        && Names.Fold(heldTitle) == Names.Fold(offeredTitle);

    /// <summary>The offer that is the held album, the best of several editions: highest tier, then most tracks.</summary>
    public static OfferedAlbumSummary? BestMatch(HeldAlbum held, IEnumerable<OfferedAlbumSummary> results) =>
        results
            .Where(result => IsSameAlbum(held.Artist, held.Title, result.Artist, result.Title))
            .OrderByDescending(result => TierOf(result.Quality))
            .ThenByDescending(result => result.TrackCount ?? 0)
            .FirstOrDefault();
}
