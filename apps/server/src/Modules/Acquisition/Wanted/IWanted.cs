using System.Text.Json.Serialization;
using Fonoteca.Acquisition.Upgrade;
using Fonoteca.Sdk.Downloads;

namespace Fonoteca.Acquisition.Wanted;

/// <summary>
/// What an account is told to get: albums it asked for, albums by the artists it follows that the
/// library does not hold, and held albums a provider sells better. What providers answered is kept and
/// is the same for every account; the library is asked at each read.
/// </summary>
public interface IWanted
{
    Task<WantedList> GetAsync(string accountId, CancellationToken cancellationToken);

    /// <summary>
    /// Asks each provider about each followed or wanted artist whose answer is older than a day or never
    /// came, and about a few of the held albums a provider might sell better.
    /// </summary>
    Task RefreshAsync(string accountId, CancellationToken cancellationToken);

    Task<WantOutcome> WantAsync(string accountId, NewWant want, CancellationToken cancellationToken);

    /// <summary>False where the account did not want it. Names alike but for case and accents are one album.</summary>
    Task<bool> UnwantAsync(string accountId, string artist, string title, CancellationToken cancellationToken);

    /// <summary>False where the names are unusable.</summary>
    Task<bool> DismissAsync(string accountId, string artist, string title, CancellationToken cancellationToken);

    /// <summary>False where the account had not dismissed it.</summary>
    Task<bool> RestoreAsync(string accountId, string artist, string title, CancellationToken cancellationToken);

    /// <summary>
    /// A provider's album for the screen that opens a row: its tracks, which of them the library holds
    /// (of <paramref name="heldAlbumId"/>, where the row is an upgrade) and whether the provider can
    /// download it. Null where there is no such provider or album. Throws <see cref="ProviderException"/> where it fails.
    /// </summary>
    Task<WantedOfferDetail?> FindOfferAsync(string providerId, string albumId, string? heldAlbumId, CancellationToken cancellationToken);
}

/// <param name="Answered">When the oldest answer used was given; null where no provider has answered.</param>
public sealed record WantedList(
    IReadOnlyList<WantedAlbum> Albums,
    IReadOnlyList<DismissedAlbum> Dismissed,
    IReadOnlyList<WantedProblem> Problems,
    DateTimeOffset? Answered);

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum WantedReason
{
    /// <summary>By an artist the account follows, and not in the library.</summary>
    Missing,

    /// <summary>The account asked for it by name, and it is not in the library.</summary>
    Requested,

    /// <summary>In the library, and a provider sells it at a higher quality.</summary>
    Upgrade,
}

/// <summary>One album, however many providers offer it; <see cref="Offers"/> is empty where none does.</summary>
/// <param name="ReleaseGroupId">The MusicBrainz release group of a requested album, where the person knew it.</param>
/// <param name="Upgrade">Set for <see cref="WantedReason.Upgrade"/> only.</param>
public sealed record WantedAlbum(
    string Artist,
    string Title,
    int? Year,
    IReadOnlyList<WantedOffer> Offers,
    WantedReason Reason = WantedReason.Missing,
    string? ReleaseGroupId = null,
    WantedUpgrade? Upgrade = null);

/// <param name="Format">What the provider says it sells, as <c>FLAC 24/192</c>: a claim.</param>
/// <param name="CanDownload">Whether the provider can fetch it now, or only search.</param>
public sealed record WantedOffer(
    string ProviderId,
    string AlbumId,
    int? TrackCount,
    string? CoverUrl,
    OfferedQuality Quality,
    string? Format = null,
    bool CanDownload = false);

/// <param name="HeldAlbumId">The library's album, which a download replaces.</param>
/// <param name="HeldFormat">What the library measured, as <c>FLAC 16/44.1</c>.</param>
/// <param name="OfferedFormat">The best of the offers' formats.</param>
public sealed record WantedUpgrade(string HeldAlbumId, string HeldFormat, string OfferedFormat);

public sealed record DismissedAlbum(string Artist, string Title, DateTimeOffset At);

/// <summary>A provider that could not be asked about an artist at the last refresh.</summary>
public sealed record WantedProblem(string Artist, string ProviderId, string Message);

/// <param name="Problem">Why the provider cannot download, where it said.</param>
public sealed record WantedOfferDetail(
    string ProviderId,
    string AlbumId,
    string Title,
    string? Artist,
    int? Year,
    string? CoverUrl,
    string Format,
    bool CanDownload,
    string? Problem,
    IReadOnlyList<OfferedTrackHeld> Tracks);
