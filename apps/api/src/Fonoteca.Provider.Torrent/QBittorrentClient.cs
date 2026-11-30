using System.Text.Json;

namespace Fonoteca.Provider.Torrent;

/// <summary>Fetches torrents with qBittorrent's WebUI API (v2), finding each again by a tag.</summary>
/// <remarks>
/// The tag is the whole of this provider's memory in qBittorrent: a restart of
/// either side finds the torrent again by it. The session cookie is kept by the
/// handler and renewed when qBittorrent answers 403.
/// </remarks>
internal sealed class QBittorrentClient(HttpClient http, TorrentSettings settings) : ITorrentClient
{
    private static readonly HashSet<string> BrokenStates = new(StringComparer.Ordinal) { "error", "missingFiles" };

    public async Task AddAsync(TorrentResult result, byte[]? torrentFile, string tag, CancellationToken cancellationToken)
    {
        // Already held (somebody added it, or an earlier download did): tag it, never add it twice.
        if (await InfoAsync($"hashes={result.InfoHash}", cancellationToken).ConfigureAwait(false) is { Count: > 0 })
        {
            using var tagged = await PostAsync("torrents/addTags", () => Form(("hashes", result.InfoHash), ("tags", tag)), cancellationToken).ConfigureAwait(false);
            return;
        }

        if (torrentFile is null && result.MagnetUrl is null)
        {
            throw new TorrentUnavailableException("The result has neither a torrent file nor a magnet link.");
        }

        // A factory, because a request that is sent again after logging in needs its body again.
        MultipartFormDataContent Add()
        {
            var form = new MultipartFormDataContent
            {
                { new StringContent(string.IsNullOrEmpty(settings.SavePath) ? settings.DownloadsPath : settings.SavePath), "savepath" },
                { new StringContent(settings.Category), "category" },
                { new StringContent(tag), "tags" },
            };

            if (torrentFile is not null) form.Add(new ByteArrayContent(torrentFile), "torrents", $"{result.InfoHash}.torrent");
            else form.Add(new StringContent(result.MagnetUrl!), "urls");

            return form;
        }

        using var added = await PostAsync("torrents/add", Add, cancellationToken).ConfigureAwait(false);

        // "Fails." is qBittorrent's whole answer for a refusal, a duplicate included: held now means somebody else's add won.
        if ((await added.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false)).StartsWith("Fails", StringComparison.Ordinal))
        {
            if (await InfoAsync($"hashes={result.InfoHash}", cancellationToken).ConfigureAwait(false) is not { Count: > 0 })
            {
                throw new TorrentUnavailableException("qBittorrent refused the torrent.");
            }

            using var tagged = await PostAsync("torrents/addTags", () => Form(("hashes", result.InfoHash), ("tags", tag)), cancellationToken).ConfigureAwait(false);
        }
    }

    public async Task<TorrentState?> FindAsync(string tag, CancellationToken cancellationToken)
    {
        var found = await InfoAsync($"tag={Uri.EscapeDataString(tag)}", cancellationToken).ConfigureAwait(false);

        return found.Count == 0 ? null : found[0];
    }

    public async Task<IReadOnlyList<TorrentFile>> FilesAsync(string hash, CancellationToken cancellationToken)
    {
        using var response = await PostAsync("torrents/files", () => Form(("hash", hash)), cancellationToken).ConfigureAwait(false);

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));

        if (document.RootElement.ValueKind != JsonValueKind.Array) return [];

        return [.. document.RootElement.EnumerateArray()
            .Where(file => file.ValueKind == JsonValueKind.Object
                && file.TryGetProperty("name", out var name) && name.ValueKind == JsonValueKind.String
                && file.TryGetProperty("size", out var size) && size.ValueKind == JsonValueKind.Number)
            .Select(file => new TorrentFile(file.GetProperty("name").GetString()!.Replace('\\', '/'), file.GetProperty("size").GetInt64()))];
    }

    public async Task UntagAsync(string hash, string tag, CancellationToken cancellationToken)
    {
        using var response = await PostAsync("torrents/removeTags", () => Form(("hashes", hash), ("tags", tag)), cancellationToken).ConfigureAwait(false);
    }

    public async Task<string?> ProblemAsync(CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(settings.QBittorrentUrl) || string.IsNullOrWhiteSpace(settings.DownloadsPath))
        {
            return "qBittorrent is not configured (Torrent:QBittorrentUrl and Torrent:DownloadsPath).";
        }

        try
        {
            using var response = await PostAsync("app/version", () => Form(), cancellationToken).ConfigureAwait(false);

            return null;
        }
        catch (TorrentUnavailableException cause)
        {
            return cause.Message;
        }
    }

    private async Task<IReadOnlyList<TorrentState>> InfoAsync(string query, CancellationToken cancellationToken)
    {
        using var response = await PostAsync($"torrents/info?{query}", () => Form(), cancellationToken).ConfigureAwait(false);

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));

        if (document.RootElement.ValueKind != JsonValueKind.Array) return [];

        return [.. document.RootElement.EnumerateArray()
            .Where(item => item.ValueKind == JsonValueKind.Object)
            .Select(item =>
            {
                var state = item.TryGetProperty("state", out var value) && value.ValueKind == JsonValueKind.String ? value.GetString()! : "unknown";

                return new TorrentState(
                    item.TryGetProperty("hash", out var hash) && hash.ValueKind == JsonValueKind.String ? hash.GetString()!.ToLowerInvariant() : string.Empty,
                    item.TryGetProperty("progress", out var progress) && progress.ValueKind == JsonValueKind.Number ? Math.Clamp(progress.GetDouble(), 0, 1) : 0,
                    state,
                    BrokenStates.Contains(state));
            })
            .Where(state => state.Hash.Length > 0)];
    }

    private static FormUrlEncodedContent Form(params (string Key, string Value)[] fields) =>
        new(fields.Select(field => KeyValuePair.Create(field.Key, field.Value)));

    private async Task<HttpResponseMessage> PostAsync(string path, Func<HttpContent> content, CancellationToken cancellationToken)
    {
        var response = await TryPostAsync(path, content(), cancellationToken).ConfigureAwait(false);

        // 403 (qBittorrent 4) or 401 (5): the session expired or never began.
        if (response.StatusCode is System.Net.HttpStatusCode.Forbidden or System.Net.HttpStatusCode.Unauthorized)
        {
            response.Dispose();

            await LogInAsync(cancellationToken).ConfigureAwait(false);

            response = await TryPostAsync(path, content(), cancellationToken).ConfigureAwait(false);
        }

        if (response.IsSuccessStatusCode) return response;

        var status = (int)response.StatusCode;

        response.Dispose();

        throw new TorrentUnavailableException($"qBittorrent answered {status}.");
    }

    private async Task<HttpResponseMessage> TryPostAsync(string path, HttpContent content, CancellationToken cancellationToken)
    {
        // The request owns the content and disposes it.
        using var request = new HttpRequestMessage(HttpMethod.Post, $"api/v2/{path}") { Content = content };

        try
        {
            return await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException cause)
        {
            throw new TorrentUnavailableException($"qBittorrent cannot be reached: {cause.Message}");
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TorrentUnavailableException("qBittorrent did not answer in time.");
        }
    }

    private async Task LogInAsync(CancellationToken cancellationToken)
    {
        using var response = await TryPostAsync(
            "auth/login", Form(("username", settings.QBittorrentUsername), ("password", settings.QBittorrentPassword)), cancellationToken).ConfigureAwait(false);

        var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

        // A wrong password is 401 in qBittorrent 5 and "Fails." in a 200 before it; success is "Ok." or, in 5, nothing at all (204).
        if (!response.IsSuccessStatusCode || body.StartsWith("Fails", StringComparison.Ordinal))
        {
            throw new TorrentUnavailableException("qBittorrent refused the user name or password.");
        }
    }
}
