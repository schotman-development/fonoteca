using Fonoteca.Download.Contract;
using Fonoteca.Providers.Qobuz;

namespace Fonoteca.Provider.Qobuz;

/// <summary>
/// Qobuz's albums and tracks as the contract states them.
/// </summary>
/// <remarks>
/// A download's id is its album's, with the tracks named after a colon when
/// only some were asked for — so the provider keeps no state at all, and a
/// restart on either side loses nothing. Preparation is instant: a Qobuz file
/// is signed when it is fetched, not before.
/// </remarks>
internal sealed class QobuzCatalogue(QobuzClient qobuz, QobuzSettings settings)
{
    public const string ProviderId = "qobuz";

    private const char TrackSeparator = ':';

    public ProviderInfo Info() =>
        new(
            ProviderId,
            "Qobuz",
            "1",
            DescribesAlbums: true,
            Configured: !string.IsNullOrWhiteSpace(settings.AppId) && !string.IsNullOrWhiteSpace(settings.UserAuthToken),
            CanDownload: !string.IsNullOrWhiteSpace(settings.AppSecret));

    public async Task<IReadOnlyList<AlbumSummaryBody>> SearchAsync(string query, int limit, CancellationToken cancellationToken)
    {
        var albums = await qobuz.SearchAlbumsAsync(query, limit, cancellationToken).ConfigureAwait(false);

        return
        [
            .. albums.Select(album => new AlbumSummaryBody(
                album.Id, album.Title, album.Artist, Year(album.ReleaseDate), album.TrackCount, album.CoverUrl, Quality(album))),
        ];
    }

    public async Task<AlbumBody?> AlbumAsync(string albumId, CancellationToken cancellationToken)
    {
        var album = await qobuz.GetAlbumAsync(albumId, cancellationToken).ConfigureAwait(false);

        return album is null
            ? null
            : new AlbumBody(
                album.Id,
                album.Title,
                album.Artist,
                album.Artists ?? [],
                album.ReleaseDate,
                album.ReleaseType,
                album.Label,
                album.Upc,
                album.TrackCount,
                album.DiscCount,
                album.CoverUrl,
                Quality(album),
                [
                    .. album.Tracks.Select(track => new TrackBody(
                        track.Id.ToString(System.Globalization.CultureInfo.InvariantCulture),
                        track.DiscNumber,
                        track.TrackNumber,
                        track.Title,
                        track.Performer,
                        track.Performers,
                        track.Composer,
                        track.Isrc,
                        track.Duration is { } length ? (long)length.TotalMilliseconds : null,
                        track.Streamable)),
                ]);
    }

    /// <summary>The id a download of these tracks carries.</summary>
    public static string DownloadId(string albumId, IReadOnlyList<string>? trackIds) =>
        trackIds is { Count: > 0 } ? $"{albumId}{TrackSeparator}{string.Join(',', trackIds)}" : albumId;

    public static (string AlbumId, IReadOnlySet<string>? TrackIds) Parse(string downloadId)
    {
        var at = downloadId.IndexOf(TrackSeparator, StringComparison.Ordinal);

        return at < 0
            ? (downloadId, null)
            : (downloadId[..at], downloadId[(at + 1)..].Split(',', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal));
    }

    public async Task<DownloadStatusBody?> StatusAsync(string downloadId, CancellationToken cancellationToken)
    {
        var (albumId, wanted) = Parse(downloadId);

        if (await AlbumAsync(albumId, cancellationToken).ConfigureAwait(false) is not { } album) return null;

        var extension = settings.FormatId == 5 ? "mp3" : "flac";

        var tracks = album.Tracks
            .Where(track => wanted is null || wanted.Contains(track.Id))
            .Select(track => track.Available
                ? new DownloadTrackBody(track.Id, TrackStates.Ready, null, extension, null, album.Quality)
                : new DownloadTrackBody(track.Id, TrackStates.Skipped, "Qobuz does not stream this track.", extension, null, null));

        return new DownloadStatusBody(DownloadStates.Ready, 1, null, [.. tracks]);
    }

    /// <summary>
    /// The encoding a download of this album comes back in: its own ceiling,
    /// capped by the format asked for.
    /// </summary>
    /// <remarks>
    /// Format 5 is the only MP3 tier, 6 is CD, 7 stops at 96 kHz and 27 at
    /// 192. A lossless album that states no ceiling is taken to be a CD, the
    /// least Qobuz sells as FLAC.
    /// </remarks>
    private OfferedQualityBody Quality(QobuzAlbum album)
    {
        if (settings.FormatId == 5) return new OfferedQualityBody(false, null, 44_100, "mp3", 320);

        var (depth, rate) = settings.FormatId switch
        {
            6 => (16, 44_100),
            7 => (24, 96_000),
            _ => (24, 192_000),
        };

        return new OfferedQualityBody(
            true,
            Math.Min(album.MaximumBitDepth ?? 16, depth),
            Math.Min((int)Math.Round((album.MaximumSamplingRate ?? 44.1) * 1000), rate),
            "flac",
            null);
    }

    private static int? Year(string? date) =>
        date is { Length: >= 4 } && int.TryParse(date.AsSpan(0, 4), out var year) ? year : null;
}
