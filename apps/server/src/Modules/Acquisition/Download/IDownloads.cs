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

    /// <summary>Newest first.</summary>
    Task<IReadOnlyList<DownloadJob>> GetAllAsync(CancellationToken cancellationToken);

    Task<DownloadJob?> FindAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Whether to file an album the library holds already, as a copy of its own.</summary>
    Task<AnswerOutcome> AnswerAsync(Guid id, bool fileAnyway, CancellationToken cancellationToken);

    /// <summary>False where it was not under way: finished, being filed, or not there.</summary>
    Task<bool> CancelAsync(Guid id, CancellationToken cancellationToken);
}
