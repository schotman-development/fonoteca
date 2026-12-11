using Fonoteca.Sdk.Downloads;

namespace Fonoteca.Acquisition.Download;

/// <summary>Albums from providers, put in the library.</summary>
public interface IDownloads
{
    /// <summary>Each configured provider; one that cannot be reached is listed with its problem.</summary>
    Task<IReadOnlyList<ProviderInfo>> GetProvidersAsync(CancellationToken cancellationToken);

    /// <summary>Null where there is no such provider. Throws <see cref="ProviderException"/> where it fails.</summary>
    Task<IReadOnlyList<OfferedAlbumSummary>?> SearchAsync(string providerId, string query, CancellationToken cancellationToken);

    /// <summary>Null where there is no such provider or album. Throws <see cref="ProviderException"/> where it fails.</summary>
    Task<OfferedAlbum?> FindAlbumAsync(string providerId, string albumId, CancellationToken cancellationToken);

    /// <param name="trackIds">The tracks to fetch; null is the whole album.</param>
    Task<StartResult> StartAsync(string providerId, string albumId, IReadOnlyList<string>? trackIds, CancellationToken cancellationToken);

    /// <summary>
    /// Fetches the whole album and puts it in place of a held one: the held album's files are archived
    /// outside the music roots and the new ones filed in its folder. Refused unless the offer is the same
    /// album, better, with no fewer tracks, file writes are allowed and an archive folder is configured.
    /// </summary>
    /// <param name="replacesAlbumId">The library's album.</param>
    Task<StartResult> StartReplacementAsync(string providerId, string albumId, string replacesAlbumId, CancellationToken cancellationToken);

    /// <summary>Newest first.</summary>
    Task<IReadOnlyList<DownloadJob>> GetAllAsync(CancellationToken cancellationToken);

    Task<DownloadJob?> FindAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Whether to file an album the library holds already, as a copy of its own.</summary>
    Task<AnswerOutcome> AnswerAsync(Guid id, bool fileAnyway, CancellationToken cancellationToken);

    /// <summary>False where it was not under way: finished, being filed, or not there.</summary>
    Task<bool> CancelAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>False where it was neither queued nor being fetched. A pause comes at the next track.</summary>
    Task<bool> PauseAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>False where it was not paused.</summary>
    Task<bool> ResumeAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>How many were paused: every queued download and the one being fetched.</summary>
    Task<int> PauseAllAsync(CancellationToken cancellationToken);

    /// <summary>How many were resumed.</summary>
    Task<int> ResumeAllAsync(CancellationToken cancellationToken);

    /// <summary>Starts a failed download again, with the tracks it was asked for.</summary>
    Task<RetryOutcome> RetryAsync(Guid id, CancellationToken cancellationToken);
}
