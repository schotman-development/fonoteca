using Fonoteca.Download.Contract;
using Microsoft.Extensions.Caching.Memory;

namespace Fonoteca.Provider.YouTube;

/// <summary>YouTube Music's albums as the contract states them, read through yt-dlp.</summary>
/// <remarks>
/// A search is one yt-dlp run for the ids and one per album for what it holds,
/// so albums are kept for a few minutes: opening a result right after a search
/// must not cost the same run again.
/// </remarks>
internal sealed class YouTubeCatalogue(YtDlp ytDlp, YouTubeSettings settings, IMemoryCache cache)
{
    public const string ProviderId = "youtube";

    private static readonly TimeSpan ListingTimeout = TimeSpan.FromSeconds(90);
    private static readonly TimeSpan KeepAlbums = TimeSpan.FromMinutes(10);
    private const int ParallelAlbums = 4;
    private const int LongestQuery = 200;

    public async Task<ProviderInfo> InfoAsync(CancellationToken cancellationToken)
    {
        var version = await Version(cancellationToken).ConfigureAwait(false);

        return new ProviderInfo(
            ProviderId,
            "YouTube Music",
            "1",
            DescribesAlbums: false,
            Configured: version is null || version.Problem is null,
            CanDownload: version is null || version.Problem is null,
            version?.Problem);
    }

    /// <summary>Throws when yt-dlp cannot be run, so a download is refused up front rather than accepted and stalled.</summary>
    public async Task EnsureRunnableAsync(CancellationToken cancellationToken)
    {
        // Asked afresh, not from the minute's memory: the binary may have gone since.
        cache.Remove("version");

        if (await Version(cancellationToken).ConfigureAwait(false) is { Problem: { } problem })
        {
            throw new YtDlpUnavailableException(problem);
        }
    }

    public async Task<IReadOnlyList<AlbumSummaryBody>> SearchAsync(string query, int limit, CancellationToken cancellationToken)
    {
        var ids = await SearchIdsAsync(query.Trim()[..Math.Min(query.Trim().Length, LongestQuery)], cancellationToken).ConfigureAwait(false);
        var wanted = ids.Take(Math.Min(limit, settings.SearchAlbums));

        var albums = await Task.WhenAll(
            wanted.Chunk(ParallelAlbums).Select(async chunk =>
                await Task.WhenAll(chunk.Select(id => AlbumAsync(id, cancellationToken))).ConfigureAwait(false)))
            .ConfigureAwait(false);

        return [.. albums.SelectMany(chunk => chunk).OfType<AlbumBody>().Select(YouTubeAlbums.Summary)];
    }

    public async Task<AlbumBody?> AlbumAsync(string albumId, CancellationToken cancellationToken)
    {
        if (!YouTubeAlbums.Id().IsMatch(albumId)) return null;

        if (cache.TryGetValue(albumId, out AlbumBody? kept)) return kept;

        var result = await ytDlp.RunAsync(
            ["--flat-playlist", "-J", "--no-warnings", YouTubeAlbums.AlbumUrl(albumId)], ListingTimeout, cancellationToken)
            .ConfigureAwait(false);

        // yt-dlp's complaint is about the page, not the music: say it was not found.
        var album = result.ExitCode == 0 ? YouTubeAlbums.Album(albumId, result.Output) : null;

        if (album is not null) cache.Set(albumId, album, KeepAlbums);

        return album;
    }

    private async Task<IReadOnlyList<string>> SearchIdsAsync(string query, CancellationToken cancellationToken)
    {
        var result = await ytDlp.RunAsync(
            ["--flat-playlist", "-J", "--no-warnings", "--playlist-end", settings.SearchAlbums.ToString(System.Globalization.CultureInfo.InvariantCulture), YouTubeAlbums.SearchUrl(query)],
            ListingTimeout,
            cancellationToken).ConfigureAwait(false);

        return result.ExitCode == 0 ? YouTubeAlbums.AlbumIds(result.Output) : [];
    }

    private sealed record VersionReading(string? Problem);

    private async Task<VersionReading?> Version(CancellationToken cancellationToken)
    {
        if (cache.TryGetValue("version", out VersionReading? kept)) return kept;

        VersionReading reading;

        try
        {
            var result = await ytDlp.RunAsync(["--version"], TimeSpan.FromSeconds(10), cancellationToken).ConfigureAwait(false);
            reading = new VersionReading(result.ExitCode == 0 ? null : $"yt-dlp exited {result.ExitCode}.");
        }
        catch (YtDlpUnavailableException cause)
        {
            reading = new VersionReading(cause.Message);
        }

        cache.Set("version", reading, TimeSpan.FromMinutes(1));

        return reading;
    }
}
