namespace Fonoteca.Provider.Torrent;

/// <summary>A torrent somebody offers, as an indexer states it.</summary>
/// <param name="InfoHash">Forty lower-case hex digits; the torrent's identity everywhere here.</param>
/// <param name="MagnetUrl">May carry nothing secret; <paramref name="DownloadUrl"/> may carry the indexer's key and never leaves this process.</param>
internal sealed record TorrentResult(
    string InfoHash,
    string Title,
    long SizeBytes,
    int Seeders,
    string? MagnetUrl,
    string? DownloadUrl);

/// <summary>Where torrents are found. Prowlarr today; Torznab (Jackett) is the next implementation.</summary>
internal interface ITorrentIndexer
{
    Task<IReadOnlyList<TorrentResult>> SearchAsync(string query, int limit, CancellationToken cancellationToken);

    /// <summary>The <c>.torrent</c> file, or null where there is none to be had (a magnet-only result).</summary>
    Task<byte[]?> TorrentFileAsync(TorrentResult result, CancellationToken cancellationToken);

    /// <summary>Null when it works, else why not, in words for a person.</summary>
    Task<string?> ProblemAsync(CancellationToken cancellationToken);
}

/// <param name="Progress">0 to 1; 1 is complete.</param>
/// <param name="State">The client's own word for it, only ever shown.</param>
/// <param name="Failed">The client says the torrent is broken (an error, missing files), not slow.</param>
internal sealed record TorrentState(string Hash, double Progress, string State, bool Failed)
{
    /// <summary>
    /// Whole and in place: a seeding state (a recheck of finished files included), since a torrent at 100%
    /// that is still downloading or moving has not put its files where they will be read.
    /// </summary>
    public bool Complete => !Failed && Progress >= 1 && (State.EndsWith("UP", StringComparison.Ordinal) || State == "uploading");
}

/// <param name="Name">Relative to the client's save path, forward slashes, the torrent's own folder first.</param>
internal sealed record TorrentFile(string Name, long SizeBytes);

/// <summary>What fetches torrents. qBittorrent today; Transmission would sit behind the same seam.</summary>
internal interface ITorrentClient
{
    /// <summary>Adds the torrent, or tags the one the client already holds, so it is found again by <paramref name="tag"/>.</summary>
    Task AddAsync(TorrentResult result, byte[]? torrentFile, string tag, CancellationToken cancellationToken);

    Task<TorrentState?> FindAsync(string tag, CancellationToken cancellationToken);

    Task<IReadOnlyList<TorrentFile>> FilesAsync(string hash, CancellationToken cancellationToken);

    /// <summary>Takes the tag off. The torrent stays and keeps seeding.</summary>
    Task UntagAsync(string hash, string tag, CancellationToken cancellationToken);

    Task<string?> ProblemAsync(CancellationToken cancellationToken);
}

/// <summary>The indexer or the client cannot be reached or refuses us: the provider is unavailable, not the request wrong.</summary>
internal sealed class TorrentUnavailableException(string message) : Exception(message);
