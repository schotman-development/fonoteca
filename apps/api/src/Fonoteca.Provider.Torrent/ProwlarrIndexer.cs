using System.Text.Json;
using System.Text.RegularExpressions;

namespace Fonoteca.Provider.Torrent;

/// <summary>Finds torrents through Prowlarr's search API, which fronts every indexer one account has set up.</summary>
internal sealed partial class ProwlarrIndexer(HttpClient http, TorrentSettings settings) : ITorrentIndexer
{
    /// <summary>Newznab's "Audio" parent category: MP3, lossless, audiobooks and the rest.</summary>
    private const string AudioCategories = "3000";

    private const int LargestTorrentFile = 5 * 1024 * 1024;
    private const int LargestSearchAnswer = 10 * 1024 * 1024;

    public async Task<IReadOnlyList<TorrentResult>> SearchAsync(string query, int limit, CancellationToken cancellationToken)
    {
        var url = $"api/v1/search?type=search&categories={AudioCategories}&limit={limit}&query={Uri.EscapeDataString(query)}";

        using var response = await SendAsync(url, cancellationToken).ConfigureAwait(false);

        try
        {
            await response.Content.LoadIntoBufferAsync(LargestSearchAnswer, cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException)
        {
            throw new TorrentUnavailableException("Prowlarr's answer is larger than this provider reads.");
        }

        var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

        return Results(json, settings.MinSeeders);
    }

    public async Task<byte[]?> TorrentFileAsync(TorrentResult result, CancellationToken cancellationToken)
    {
        // Only Prowlarr's own address: a download link is a URL somebody else wrote.
        if (!Uri.TryCreate(result.DownloadUrl, UriKind.Absolute, out var link)
            || link.Host != http.BaseAddress?.Host
            || link.Port != http.BaseAddress.Port)
        {
            return null;
        }

        using var response = await SendAsync(link.PathAndQuery.TrimStart('/'), cancellationToken, allowFailure: true).ConfigureAwait(false);

        // A redirect to a magnet link is not a file, and is not followed.
        if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength > LargestTorrentFile) return null;

        try
        {
            await response.Content.LoadIntoBufferAsync(LargestTorrentFile, cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException)
        {
            return null;
        }

        var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);

        return bytes.Length is > 0 and <= LargestTorrentFile && bytes[0] == (byte)'d' ? bytes : null;
    }

    public async Task<string?> ProblemAsync(CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(settings.ProwlarrUrl) || string.IsNullOrWhiteSpace(settings.ProwlarrApiKey))
        {
            return "Prowlarr is not configured (Torrent:ProwlarrUrl and Torrent:ProwlarrApiKey).";
        }

        try
        {
            using var response = await SendAsync("api/v1/system/status", cancellationToken).ConfigureAwait(false);

            return null;
        }
        catch (TorrentUnavailableException cause)
        {
            return cause.Message;
        }
    }

    /// <summary>Results with a usable info hash and someone seeding, best seeded first, one per hash.</summary>
    internal static IReadOnlyList<TorrentResult> Results(string json, int minSeeders)
    {
        JsonDocument document;

        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException)
        {
            return [];
        }

        using (document)
        {
            if (document.RootElement.ValueKind != JsonValueKind.Array) return [];

            return [.. document.RootElement.EnumerateArray()
                .Select(Result)
                .OfType<TorrentResult>()
                .Where(result => result.Seeders >= minSeeders)
                .GroupBy(result => result.InfoHash)
                .Select(group => group.MaxBy(result => result.Seeders)!)
                .OrderByDescending(result => result.Seeders)];
        }
    }

    private static TorrentResult? Result(JsonElement item)
    {
        if (item.ValueKind != JsonValueKind.Object || Text(item, "protocol") is not "torrent" || Text(item, "title") is not { Length: > 0 } title)
        {
            return null;
        }

        var magnet = Text(item, "magnetUrl") is { } text && text.StartsWith("magnet:", StringComparison.OrdinalIgnoreCase) && !text.Any(char.IsControl) && !text.Any(char.IsWhiteSpace) ? text : null;
        var hash = (Text(item, "infoHash") ?? HashInMagnet(magnet))?.ToLowerInvariant();

        if (hash is null || !Hash().IsMatch(hash)) return null;

        // A magnet naming another torrent than the hash would add that other torrent under this id.
        if (magnet is not null && !string.Equals(HashInMagnet(magnet), hash, StringComparison.OrdinalIgnoreCase)) magnet = null;

        return new TorrentResult(
            hash,
            title,
            item.TryGetProperty("size", out var size) && size.ValueKind == JsonValueKind.Number && size.TryGetInt64(out var bytes) ? bytes : 0,
            item.TryGetProperty("seeders", out var seeders) && seeders.ValueKind == JsonValueKind.Number && seeders.TryGetInt32(out var count) ? count : 0,
            magnet,
            Text(item, "downloadUrl"));
    }

    private static string? HashInMagnet(string? magnet) =>
        magnet is not null && MagnetHash().Match(magnet) is { Success: true } match ? match.Groups[1].Value : null;

    private static string? Text(JsonElement item, string name) =>
        item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private async Task<HttpResponseMessage> SendAsync(string relativeUrl, CancellationToken cancellationToken, bool allowFailure = false)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, relativeUrl);
        request.Headers.Add("X-Api-Key", settings.ProwlarrApiKey);

        HttpResponseMessage response;

        try
        {
            // Headers first: the callers cap what they read, and a default send would buffer whatever was sent.
            response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException cause)
        {
            throw new TorrentUnavailableException($"Prowlarr cannot be reached: {cause.Message}");
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TorrentUnavailableException("Prowlarr did not answer in time.");
        }

        if (response.IsSuccessStatusCode || allowFailure) return response;

        var status = (int)response.StatusCode;

        response.Dispose();

        throw new TorrentUnavailableException(status is 401 or 403
            ? "Prowlarr refused the API key."
            : $"Prowlarr answered {status}.");
    }

    [GeneratedRegex(@"^[0-9a-f]{40}\z")]
    private static partial Regex Hash();

    [GeneratedRegex(@"xt=urn:btih:([0-9a-fA-F]{40})(?:&|$)")]
    private static partial Regex MagnetHash();
}
