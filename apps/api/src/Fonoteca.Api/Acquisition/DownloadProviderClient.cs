using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Fonoteca.Domain.Abstractions;
using Fonoteca.Domain.Acquisition;
using Fonoteca.Domain.Catalogue;
using Fonoteca.Download.Contract;

namespace Fonoteca.Api.Acquisition;

/// <summary>
/// One configured download provider, spoken to over the contract in
/// <c>docs/download-providers.md</c>.
/// </summary>
/// <remarks>
/// <b>This is the trust boundary.</b> A provider is somebody else's program,
/// possibly written by somebody else, and everything it sends is data: ids are
/// escaped into URLs, counts are bounded, a track's extension must be one the
/// library catalogues, and the bytes are held to the length it declared.
/// Text is cleaned of control characters (a NUL is refused by PostgreSQL and a
/// newline is a menace in every log) and cut to what a column holds, so what
/// comes out of here can be stored. Names still become paths only through
/// <c>StagedFileName</c>, which does that at the one place a path is made.
/// Ids are held to what survives as one URL segment: "." and ".." do not.
///
/// Failures are the two the rest of acquisition already knows. A refusal that
/// something must change for (401, 403, 400) is
/// <see cref="ProviderRejectedException"/>: retrying is waste and the album
/// stops. Anything transient (a 5xx, a dropped connection, a timeout) is
/// <see cref="ProviderUnavailableException"/>.
/// </remarks>
public sealed class DownloadProviderClient(string id, HttpClient http, HttpClient bytes)
{
    /// <summary>The most albums or tracks a provider may list in one answer.</summary>
    private const int MostItems = 5_000;

    /// <summary>The longest title, name or message kept: the width of the columns they land in.</summary>
    private const int LongestText = 500;

    private const int LongestId = 200;

    public string Id { get; } = id;

    private string _name = id;

    /// <summary>Its own name for itself, once asked; the id before then.</summary>
    public string Name => _name;

    public async Task<ProviderInfo> InfoAsync(CancellationToken cancellationToken)
    {
        var info = await GetAsync<ProviderInfo>(ContractRoutes.Provider, cancellationToken).ConfigureAwait(false);
        _name = string.IsNullOrWhiteSpace(info.Name) ? Id : Clean(info.Name, 100)!;
        return info;
    }

    public async Task<IReadOnlyList<AlbumSummaryBody>> SearchAsync(
        string query,
        int limit,
        CancellationToken cancellationToken)
    {
        var found = await GetAsync<List<AlbumSummaryBody>>(
                $"{ContractRoutes.Albums}?query={Uri.EscapeDataString(query)}&limit={limit}", cancellationToken)
            .ConfigureAwait(false);

        return [.. found.Take(Math.Min(limit, MostItems))];
    }

    /// <summary>The album as the provider stated it, or null where it has none.</summary>
    public async Task<AlbumBody?> GetAlbumBodyAsync(string albumId, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(http, HttpMethod.Get, ContractRoutes.Album(UsableId(albumId)), null, cancellationToken)
            .ConfigureAwait(false);

        return response.StatusCode == HttpStatusCode.NotFound
            ? null
            : await ReadAsync<AlbumBody>(response, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The album, bounded and typed for the library, or null where the provider has none.</summary>
    public async Task<OfferedAlbum?> GetAlbumAsync(string albumId, CancellationToken cancellationToken) =>
        await GetAlbumBodyAsync(albumId, cancellationToken).ConfigureAwait(false) is { } body ? Offer(body) : null;

    /// <summary>Asks the provider to start getting these tracks ready.</summary>
    public async Task<string> StartAsync(
        string albumId,
        IReadOnlyList<string>? trackIds,
        CancellationToken cancellationToken)
    {
        UsableId(albumId);

        using var response = await SendAsync(
                http, HttpMethod.Post, ContractRoutes.Downloads,
                JsonContent.Create(new StartDownloadBody(albumId, trackIds), options: ContractJson.Options),
                cancellationToken)
            .ConfigureAwait(false);

        var started = await ReadAsync<DownloadStarted>(response, cancellationToken).ConfigureAwait(false);

        return IsUsableId(started.Id)
            ? started.Id
            : throw new ProviderRejectedException(Name, $"{Name} accepted the download but named no usable id for it.");
    }

    public async Task<DownloadStatusBody?> StatusAsync(string downloadId, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(http, HttpMethod.Get, ContractRoutes.Download(UsableId(downloadId)), null, cancellationToken)
            .ConfigureAwait(false);

        // The provider lost it — a restart with no state of its own.
        if (response.StatusCode == HttpStatusCode.NotFound) return null;

        var status = await ReadAsync<DownloadStatusBody>(response, cancellationToken).ConfigureAwait(false);

        var tracks = (status.Tracks ?? []).Take(MostItems).ToList();

        return tracks.Exists(track => !IsUsableId(track.Id))
            ? throw new ProviderRejectedException(Name, $"{Name} named a track with no usable id.")
            : status with
            {
                Progress = double.IsFinite(status.Progress) ? Math.Clamp(status.Progress, 0, 1) : 0,
                Message = Clean(status.Message),
                Tracks = [.. tracks.Select(track => track with { Reason = Clean(track.Reason), Extension = Clean(track.Extension, 16) })],
            };
    }

    /// <summary>Tells the provider it may forget a download. Best effort: a refusal is not worth failing for.</summary>
    public async Task ForgetAsync(string downloadId, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await SendAsync(http, HttpMethod.Delete, ContractRoutes.Download(UsableId(downloadId)), null, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (ProviderException)
        {
        }
    }

    /// <summary>
    /// Opens a prepared track's bytes. The caller disposes the response, and
    /// holds what it reads to <see cref="HttpContentHeaders.ContentLength"/>.
    /// </summary>
    /// <exception cref="ProviderUnavailableException">It states no length: a body that may be cut short unnoticed.</exception>
    public async Task<HttpResponseMessage> OpenTrackAsync(
        string downloadId,
        string trackId,
        CancellationToken cancellationToken)
    {
        var response = await SendAsync(
                bytes, HttpMethod.Get, ContractRoutes.Track(UsableId(downloadId), UsableId(trackId)), null, cancellationToken,
                HttpCompletionOption.ResponseHeadersRead)
            .ConfigureAwait(false);

        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            var why = await Problem(response, cancellationToken).ConfigureAwait(false);
            response.Dispose();

            throw new TrackNotOfferedException(Name, why);
        }

        if (response.Content.Headers.ContentLength is null)
        {
            response.Dispose();

            throw new ProviderUnavailableException(
                Name, $"{Name} sent a track with no Content-Length, so a short transfer could not be told from a whole one.");
        }

        return response;
    }

    /// <summary>The contract's album in the shape the rest of acquisition reads.</summary>
    private OfferedAlbum Offer(AlbumBody album)
    {
        if (!IsUsableId(album.Id) || string.IsNullOrWhiteSpace(album.Title))
        {
            throw new ProviderRejectedException(Name, $"{Name} sent an album with no usable id or no title.");
        }

        var listed = (album.Tracks ?? []).Take(MostItems).ToList();

        if (listed.Exists(track => !IsUsableId(track.Id)))
        {
            throw new ProviderRejectedException(Name, $"{Name} sent a track with no usable id.");
        }

        var tracks = listed
            .Select(track => new OfferedTrack(
                track.Id,
                Math.Max(track.Disc, 1),
                Math.Max(track.Position, 0),
                Clean(track.Title) ?? string.Empty,
                Clean(track.Performer),
                Clean(track.Performers, 2_000),
                Clean(track.Composer),
                Clean(track.Isrc, 32),
                track.DurationMs is { } ms and >= 0 ? TimeSpan.FromMilliseconds(ms) : null,
                track.Available))
            .ToList();

        return new OfferedAlbum(
            Id,
            album.Id,
            Clean(album.Title)!,
            Clean(album.Artist),
            [.. (album.Artists ?? []).Take(100).Select(artist => Clean(artist)).OfType<string>()],
            Clean(album.ReleaseDate, 32),
            Clean(album.ReleaseType, 64),
            Clean(album.Label),
            Clean(album.Barcode, 64),
            Math.Max(album.TrackCount, tracks.Count),
            Math.Max(album.DiscCount, 1),
            Clean(album.CoverUrl, 2_000),
            Quality(album.Quality),
            tracks);
    }

    /// <summary>
    /// Text a provider sent, fit to store and print: control characters gone,
    /// cut to <paramref name="longest"/> characters without splitting a pair.
    /// </summary>
    internal static string? Clean(string? text, int longest = LongestText)
    {
        if (text is null) return null;

        var kept = string.Concat(text.Where(character => !char.IsControl(character)));

        if (kept.Length <= longest) return kept;

        var cut = char.IsHighSurrogate(kept[longest - 1]) ? longest - 1 : longest;

        return kept[..cut];
    }

    /// <summary>
    /// An id that stays one URL segment and fits its column. "." and ".." are
    /// escaped to themselves and then collapsed by the HTTP client, so a request
    /// for them would reach a different route.
    /// </summary>
    internal static bool IsUsableId(string? id) =>
        !string.IsNullOrWhiteSpace(id)
        && id.Length <= LongestId
        && id is not "." and not ".."
        && !id.Any(char.IsControl);

    private string UsableId(string id) =>
        IsUsableId(id) ? id : throw new ProviderRejectedException(Name, $"'{Clean(id, 40)}' is not an id {Name} can be asked about.");

    internal static OfferedQuality Quality(OfferedQualityBody? body) =>
        body is null
            ? new OfferedQuality(Lossless: false)
            : new OfferedQuality(body.Lossless, body.BitDepth, body.SampleRateHz, body.Codec, body.BitrateKbps);

    private async Task<T> GetAsync<T>(string route, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(http, HttpMethod.Get, route, null, cancellationToken).ConfigureAwait(false);
        return await ReadAsync<T>(response, cancellationToken).ConfigureAwait(false);
    }

    private async Task<T> ReadAsync<T>(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            return await response.Content.ReadFromJsonAsync<T>(ContractJson.Options, cancellationToken).ConfigureAwait(false)
                ?? throw new ProviderRejectedException(Name, $"{Name} answered with nothing.");
        }
        catch (System.Text.Json.JsonException cause)
        {
            throw new ProviderRejectedException(Name, $"{Name} answered with something this server does not understand: {cause.Message}", cause);
        }
    }

    private async Task<HttpResponseMessage> SendAsync(
        HttpClient client,
        HttpMethod method,
        string route,
        HttpContent? content,
        CancellationToken cancellationToken,
        HttpCompletionOption completion = HttpCompletionOption.ResponseContentRead)
    {
        // Relative, so a provider behind a path prefix keeps it.
        using var request = new HttpRequestMessage(method, route.TrimStart('/')) { Content = content };

        HttpResponseMessage response;

        try
        {
            response = await client.SendAsync(request, completion, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception cause) when (cause is HttpRequestException or TaskCanceledException or Polly.ExecutionRejectedException && !cancellationToken.IsCancellationRequested)
        {
            throw new ProviderUnavailableException(Name, $"{Name} could not be reached: {cause.Message}", cause);
        }

        if (response.IsSuccessStatusCode || response.StatusCode == HttpStatusCode.NotFound)
        {
            return response;
        }

        var detail = await Problem(response, cancellationToken).ConfigureAwait(false);
        var status = response.StatusCode;
        response.Dispose();

        throw status is >= HttpStatusCode.InternalServerError or HttpStatusCode.TooManyRequests or HttpStatusCode.RequestTimeout
            ? new ProviderUnavailableException(Name, $"{Name} answered {(int)status}: {detail}")
            : new ProviderRejectedException(Name, $"{Name} refused: {detail}");
    }

    /// <summary>What a failed response says, bounded: it is shown to a person.</summary>
    private static async Task<string> Problem(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            var text = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

            if (text.Length == 0) return response.ReasonPhrase ?? response.StatusCode.ToString();

            using var json = System.Text.Json.JsonDocument.Parse(text);

            if (json.RootElement.ValueKind == System.Text.Json.JsonValueKind.Object
                && json.RootElement.TryGetProperty("detail", out var detail)
                && detail.GetString() is { Length: > 0 } words)
            {
                return Clip(words);
            }

            return Clip(text);
        }
        catch (System.Text.Json.JsonException)
        {
            return response.ReasonPhrase ?? response.StatusCode.ToString();
        }
    }

    private static string Clip(string text) => Clean(text) ?? string.Empty;
}

/// <summary>
/// The provider answered, and the answer is that it will not serve this track:
/// not at this quality, not in this region, not at all.
/// </summary>
/// <remarks>
/// Neither of the two failures, because neither response fits: retrying changes
/// nothing, and nothing needs fixing in a setting. The album goes on and the
/// track is reported skipped with the provider's reason.
/// </remarks>
public sealed class TrackNotOfferedException(string provider, string reason) : ProviderException(provider, reason);
