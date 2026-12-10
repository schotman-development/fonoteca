namespace Fonoteca.Sdk.Downloads;

/// <summary>
/// Contract v1 (<c>docs/download-providers.md</c>) as an interface: what a provider answers, whether it
/// is a service over HTTP or a plugin in the process. An id a provider returns is non-blank, at most
/// 200 characters, free of control characters and not <c>.</c> or <c>..</c>.
/// </summary>
public interface IDownloadProvider
{
    Task<ProviderInfo> GetInfoAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<OfferedAlbumSummary>> SearchAsync(string query, int limit, CancellationToken cancellationToken);

    /// <summary>Null where it has no such album.</summary>
    Task<OfferedAlbum?> FindAlbumAsync(string albumId, CancellationToken cancellationToken);

    /// <summary>Starts any preparation the provider needs; the id it answers is its own.</summary>
    Task<string> StartAsync(string albumId, IReadOnlyList<string>? trackIds, CancellationToken cancellationToken);

    Task<PreparationStatus> GetStatusAsync(string downloadId, CancellationToken cancellationToken);

    /// <summary>
    /// Writes the track's audio to <paramref name="destination"/>, a file that does not exist, and returns
    /// its length. Throws <see cref="ProviderException"/> with <see cref="ProviderFailure.NotFound"/> where
    /// the track is not on offer, and leaves no file where it fails.
    /// </summary>
    Task<long> FetchTrackAsync(string downloadId, string trackId, string destination, CancellationToken cancellationToken);

    /// <summary>The provider forgets the download; asking twice is fine.</summary>
    Task ForgetAsync(string downloadId, CancellationToken cancellationToken);
}

public enum ProviderFailure
{
    Other,

    /// <summary>There is no such album, download or track.</summary>
    NotFound,

    /// <summary>The provider refused the request itself, as a bad credential: asking again for the next track will not help.</summary>
    Refused,
}

/// <summary>A provider could not do what was asked; <see cref="Exception.Message"/> is words for a person.</summary>
public sealed class ProviderException(string message, ProviderFailure failure = ProviderFailure.Other, Exception? inner = null)
    : Exception(message, inner)
{
    public ProviderFailure Failure { get; } = failure;

    public bool StopsTheAlbum => Failure == ProviderFailure.Refused;
}
