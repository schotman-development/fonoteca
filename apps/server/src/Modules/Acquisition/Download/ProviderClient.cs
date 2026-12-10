using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Fonoteca.Sdk.Downloads;

namespace Fonoteca.Acquisition.Download;

/// <summary>One provider, over contract v1.</summary>
internal sealed class ProviderClient(HttpClient http) : IDownloadProvider
{
    /// <summary>How long a body may give nothing before the track is given up on.</summary>
    private static readonly TimeSpan StallTimeout = TimeSpan.FromSeconds(60);

    private const int BufferBytes = 81920;

    public async Task<ProviderInfo> GetInfoAsync(CancellationToken cancellationToken) =>
        await ReadAsync<ProviderInfo>(HttpMethod.Get, ProviderRoutes.Provider, null, cancellationToken).ConfigureAwait(false)
        ?? throw new ProviderException("The provider answered nothing about itself");

    public async Task<IReadOnlyList<OfferedAlbumSummary>> SearchAsync(string query, int limit, CancellationToken cancellationToken) =>
        await ReadAsync<List<OfferedAlbumSummary>>(
            HttpMethod.Get,
            $"{ProviderRoutes.Albums}?query={Uri.EscapeDataString(query)}&limit={limit}",
            null,
            cancellationToken).ConfigureAwait(false)
        ?? [];

    /// <summary>Null where the provider has no such album.</summary>
    public async Task<OfferedAlbum?> FindAlbumAsync(string albumId, CancellationToken cancellationToken)
    {
        try
        {
            return await ReadAsync<OfferedAlbum>(HttpMethod.Get, ProviderRoutes.Album(albumId), null, cancellationToken).ConfigureAwait(false);
        }
        catch (ProviderException refused) when (refused.Failure == ProviderFailure.NotFound)
        {
            return null;
        }
    }

    /// <summary>Starts the provider's preparation; the id it answers is the provider's own.</summary>
    public async Task<string> StartAsync(string albumId, IReadOnlyList<string>? trackIds, CancellationToken cancellationToken)
    {
        var started = await ReadAsync<DownloadStarted>(
            HttpMethod.Post,
            ProviderRoutes.Downloads,
            JsonContent.Create(new StartDownloadBody(albumId, trackIds), options: ProviderJson.Options),
            cancellationToken).ConfigureAwait(false);
        return ProviderIds.IsValid(started?.Id)
            ? started!.Id
            : throw new ProviderException("The provider answered a download without a usable id");
    }

    public async Task<PreparationStatus> GetStatusAsync(string downloadId, CancellationToken cancellationToken) =>
        await ReadAsync<PreparationStatus>(HttpMethod.Get, ProviderRoutes.Download(downloadId), null, cancellationToken).ConfigureAwait(false)
        ?? throw new ProviderException("The provider answered nothing about the download");

    /// <summary>The provider forgets the download; asking twice is fine.</summary>
    public async Task ForgetAsync(string downloadId, CancellationToken cancellationToken) =>
        await ReadAsync<object>(HttpMethod.Delete, ProviderRoutes.Download(downloadId), null, cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// Writes a track to <paramref name="destination"/>, which must not exist, and returns its length.
    /// A body that is not exactly as long as the provider said, or that stalls, leaves no file.
    /// </summary>
    public async Task<long> FetchTrackAsync(string downloadId, string trackId, string destination, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, ProviderRoutes.Track(downloadId, trackId));
        using var response = await SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        var expected = response.Content.Headers.ContentLength
            ?? throw new ProviderException("The provider sent a track without saying how long it is");
        try
        {
            using var body = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            using var file = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            var written = await CopyAsync(body, file, cancellationToken).ConfigureAwait(false);
            if (written != expected)
            {
                throw new ProviderException($"The provider sent {written} bytes of a track it said was {expected}");
            }

            return written;
        }
        catch
        {
            File.Delete(destination);
            throw;
        }
    }

    private static async Task<long> CopyAsync(Stream from, Stream to, CancellationToken cancellationToken)
    {
        var buffer = new byte[BufferBytes];
        long total = 0;
        while (true)
        {
            using var stall = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            stall.CancelAfter(StallTimeout);
            int read;
            try
            {
                read = await from.ReadAsync(buffer, stall.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                throw new ProviderException("The provider stopped sending a track");
            }

            if (read == 0)
            {
                return total;
            }

            await to.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
            total += read;
        }
    }

    private async Task<T?> ReadAsync<T>(HttpMethod method, string path, HttpContent? content, CancellationToken cancellationToken)
        where T : class
    {
        using var request = new HttpRequestMessage(method, path) { Content = content };
        using var response = await SendAsync(request, HttpCompletionOption.ResponseContentRead, cancellationToken).ConfigureAwait(false);
        if (response.Content.Headers.ContentLength == 0 || response.StatusCode == HttpStatusCode.NoContent)
        {
            return null;
        }

        try
        {
            return await response.Content.ReadFromJsonAsync<T>(ProviderJson.Options, cancellationToken).ConfigureAwait(false);
        }
        catch (JsonException wrong)
        {
            throw new ProviderException("The provider answered something that is not contract v1", FailureOf(response.StatusCode), wrong);
        }
    }

    private async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        HttpCompletionOption completion,
        CancellationToken cancellationToken)
    {
        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(request, completion, cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException unreachable)
        {
            throw new ProviderException("The provider could not be reached", inner: unreachable);
        }
        catch (TaskCanceledException timedOut) when (!cancellationToken.IsCancellationRequested)
        {
            throw new ProviderException("The provider did not answer in time", inner: timedOut);
        }

        if (response.IsSuccessStatusCode)
        {
            return response;
        }

        using (response)
        {
            throw new ProviderException(await ProblemDetailAsync(response, cancellationToken).ConfigureAwait(false), FailureOf(response.StatusCode));
        }
    }

    private static ProviderFailure FailureOf(HttpStatusCode status) =>
        status == HttpStatusCode.NotFound ? ProviderFailure.NotFound
        : (int)status is >= 400 and < 500 ? ProviderFailure.Refused
        : ProviderFailure.Other;

    private static async Task<string> ProblemDetailAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var fallback = $"The provider answered {(int)response.StatusCode}";
        if (response.Content.Headers.ContentType?.MediaType?.EndsWith("json", StringComparison.OrdinalIgnoreCase) != true)
        {
            return fallback;
        }

        try
        {
            using var problem = await JsonDocument.ParseAsync(
                await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false),
                cancellationToken: cancellationToken).ConfigureAwait(false);
            return problem.RootElement.ValueKind == JsonValueKind.Object
                && problem.RootElement.TryGetProperty("detail", out var detail)
                && detail.ValueKind == JsonValueKind.String
                && !string.IsNullOrWhiteSpace(detail.GetString())
                    ? ProviderText.Clean(detail.GetString()!)
                    : fallback;
        }
        catch (JsonException)
        {
            return fallback;
        }
    }

    public static ProviderClient For(string url, string token, HttpMessageHandler? handler = null)
    {
        var http = handler is null
            ? new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false })
            : new HttpClient(handler, disposeHandler: false);
        http.BaseAddress = new Uri(url);
        http.Timeout = TimeSpan.FromSeconds(30);
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return new ProviderClient(http);
    }
}
