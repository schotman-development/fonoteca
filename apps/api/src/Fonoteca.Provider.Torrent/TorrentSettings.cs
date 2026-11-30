namespace Fonoteca.Provider.Torrent;

/// <summary>What this provider needs to find torrents (Prowlarr) and fetch them (qBittorrent).</summary>
public sealed class TorrentSettings
{
    /// <summary>Prowlarr's address, e.g. <c>http://localhost:9696</c>. Empty means not configured.</summary>
    public string ProwlarrUrl { get; init; } = string.Empty;

    /// <summary>Prowlarr's API key (Settings, General). A secret: a credential, never the environment file.</summary>
    public string ProwlarrApiKey { get; init; } = string.Empty;

    /// <summary>qBittorrent's WebUI address. Empty means not configured.</summary>
    public string QBittorrentUrl { get; init; } = string.Empty;

    public string QBittorrentUsername { get; init; } = string.Empty;

    public string QBittorrentPassword { get; init; } = string.Empty;

    /// <summary>The category qBittorrent files this provider's torrents under, so they are easy to tell from its own.</summary>
    public string Category { get; init; } = "fonoteca";

    /// <summary>Where qBittorrent's downloads are, <b>as this process sees them</b>: the bytes are served from here.</summary>
    public string DownloadsPath { get; init; } = string.Empty;

    /// <summary>The same directory as qBittorrent sees it (they differ when it runs in a container). Defaults to <see cref="DownloadsPath"/>.</summary>
    public string SavePath { get; init; } = string.Empty;

    /// <summary>Where a download's small state file waits. Survives a restart, so it is not a temp directory.</summary>
    public string StatePath { get; init; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "fonoteca-provider-torrent");

    /// <summary>A result nobody seeds will never finish.</summary>
    public int MinSeeders { get; init; } = 1;

    /// <summary>How many results a search returns at most.</summary>
    public int SearchResults { get; init; } = 25;
}
