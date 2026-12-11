using Fonoteca.Library.Browsing;

namespace Fonoteca.Library.Playlists;

/// <summary>What a shop sells of an album the library holds, better than it is, as Acquisition knows it; the host answers.</summary>
/// <param name="HeldAlbumId">The library's album.</param>
/// <param name="OfferedFormat">As <c>FLAC 24/96</c>: the provider's claim.</param>
public sealed record BetterQualityOffer(string HeldAlbumId, string ProviderId, string OfferedAlbumId, string OfferedFormat);

public interface IBetterQualityOffers
{
    /// <param name="accountId">Whoever asks: what an account dismissed is not offered it.</param>
    Task<IReadOnlyList<BetterQualityOffer>> FindAsync(string accountId, IReadOnlyCollection<string> heldAlbumIds, CancellationToken cancellationToken);
}

/// <summary>A line whose song the library lost, and the same recording it holds in another file.</summary>
/// <param name="Position">Of the line, from zero.</param>
public sealed record RelinkSuggestion(int Position, string Location, string? Title, string? Artist, string ListedFormat, Song Found, string FoundFormat);

/// <param name="Album">The album the playlist's songs are of, held below what a provider sells.</param>
public sealed record BetterQualitySuggestion(
    string HeldAlbumId,
    string? Artist,
    string Title,
    string HeldFormat,
    string OfferedFormat,
    string ProviderId,
    string OfferedAlbumId);

/// <summary>The positions of one recording that is in the playlist more than once, the first of them kept.</summary>
public sealed record DuplicateSuggestion(string Title, string? Artist, IReadOnlyList<int> Positions);

public sealed record PlaylistImprovements(
    IReadOnlyList<RelinkSuggestion> MissingFiles,
    IReadOnlyList<BetterQualitySuggestion> BetterQuality,
    IReadOnlyList<DuplicateSuggestion> Duplicates);

/// <summary>
/// Repairs for a static playlist. The first and last are applied here; better quality is a download,
/// which costs money, so it is only suggested and the person starts it.
/// </summary>
public interface IPlaylistImprovements
{
    /// <summary>Null where there is no such playlist, or it is a smart one: its rules choose its songs.</summary>
    Task<PlaylistImprovements?> FindAsync(string playlistId, string accountId, MusicScope scope, CancellationToken cancellationToken);

    /// <summary>Points each such line at the song held now; how many, or null where there is no such playlist.</summary>
    Task<int?> RelinkMissingFilesAsync(string playlistId, MusicScope scope, CancellationToken cancellationToken);

    /// <summary>Takes out every repeat of a recording; how many, or null where there is no such playlist.</summary>
    Task<int?> RemoveDuplicatesAsync(string playlistId, MusicScope scope, CancellationToken cancellationToken);
}

/// <summary>What stands until the host says what a shop sells: nothing.</summary>
internal sealed class NoBetterQualityOffers : IBetterQualityOffers
{
    public Task<IReadOnlyList<BetterQualityOffer>> FindAsync(string accountId, IReadOnlyCollection<string> heldAlbumIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<BetterQualityOffer>>([]);
}
