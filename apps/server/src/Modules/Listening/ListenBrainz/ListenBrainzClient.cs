using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Fonoteca.Listening.ListenBrainz;

/// <summary>ListenBrainz's web API, as far as this server uses it.</summary>
internal sealed class ListenBrainzClient : IDisposable
{
    /// <summary>The most a page of listens or loves holds.</summary>
    public const int PageSize = 1000;

    private readonly HttpClient _http;

    public ListenBrainzClient(HttpMessageHandler handler, Uri baseUrl)
    {
        _http = new HttpClient(handler) { BaseAddress = baseUrl, Timeout = TimeSpan.FromSeconds(30) };

        // ListenBrainz asks for a User-Agent and blocks requests without one.
        _http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Fonoteca", "1"));
    }

    public void Dispose() => _http.Dispose();

    /// <summary>The ListenBrainz user the token belongs to, null for a token it does not know.</summary>
    public async Task<string?> ValidateTokenAsync(string token, CancellationToken cancellationToken)
    {
        var answer = await GetAsync("1/validate-token", token, cancellationToken).ConfigureAwait(false);
        return answer["valid"]?.GetValue<bool>() == true ? answer["user_name"]?.GetValue<string>() : null;
    }

    public Task SubmitPlayingNowAsync(string token, ListenedTrack track, CancellationToken cancellationToken) =>
        SubmitAsync(token, "playing_now", [new JsonObject { ["track_metadata"] = Metadata(track) }], cancellationToken);

    /// <summary>At most <see cref="PageSize"/> listens, as they were heard.</summary>
    public Task SubmitListensAsync(
        string token,
        IReadOnlyList<(DateTimeOffset At, ListenedTrack Track)> listens,
        CancellationToken cancellationToken) =>
        SubmitAsync(
            token,
            "import",
            listens
                .Select(listen => new JsonObject
                {
                    ["listened_at"] = listen.At.ToUnixTimeSeconds(),
                    ["track_metadata"] = Metadata(listen.Track),
                })
                .ToList(),
            cancellationToken);

    /// <summary>
    /// The listens before <paramref name="before"/>, newest first, with <see cref="Page{TItem}.Next"/> the second after the oldest read, so that others of that second are on the next page; those ListenBrainz matched to no
    /// recording are not in <see cref="Page{TItem}.Items"/>.
    /// </summary>
    public async Task<Page<(DateTimeOffset At, string RecordingId)>> GetListensAsync(
        string user,
        string token,
        DateTimeOffset? before,
        CancellationToken cancellationToken)
    {
        var path = $"1/user/{Uri.EscapeDataString(user)}/listens?count={PageSize}"
            + (before is { } time ? $"&max_ts={time.ToUnixTimeSeconds()}" : "");
        var listens = (await GetAsync(path, token, cancellationToken).ConfigureAwait(false))["payload"]?["listens"]
            as JsonArray ?? [];
        var heard = listens
            .Select(listen => (
                At: listen?["listened_at"]?.GetValue<long>(),
                RecordingId: listen?["track_metadata"]?["mbid_mapping"]?["recording_mbid"]?.GetValue<string>()
                    ?? listen?["track_metadata"]?["additional_info"]?["recording_mbid"]?.GetValue<string>()))
            .Where(listen => listen.At is not null)
            .ToList();
        return new(
            heard
                .Where(listen => listen.RecordingId is not null)
                .Select(listen => (DateTimeOffset.FromUnixTimeSeconds(listen.At!.Value), listen.RecordingId!))
                .ToList(),
            heard.Count,
            heard.Count < PageSize,
            heard.Count == 0 ? null : DateTimeOffset.FromUnixTimeSeconds(heard.Min(listen => listen.At!.Value) + 1));
    }

    /// <summary>The recordings the user has loved, from the <paramref name="offset"/>th.</summary>
    public async Task<Page<string>> GetLovedAsync(
        string user,
        string token,
        int offset,
        CancellationToken cancellationToken)
    {
        var path = $"1/feedback/user/{Uri.EscapeDataString(user)}/get-feedback?score=1&count={PageSize}&offset={offset}";
        var feedback = (await GetAsync(path, token, cancellationToken).ConfigureAwait(false))["feedback"]
            as JsonArray ?? [];
        var recordings = feedback
            .Select(item => item?["recording_mbid"]?.GetValue<string>())
            .OfType<string>()
            .ToList();
        return new(recordings, feedback.Count, feedback.Count < PageSize, null);
    }

    private static JsonObject Metadata(ListenedTrack track)
    {
        var info = new JsonObject { ["submission_client"] = "Fonoteca" };
        if (track.RecordingId is not null)
        {
            info["recording_mbid"] = track.RecordingId;
        }

        if (track.Duration is { } duration && duration > TimeSpan.Zero)
        {
            info["duration_ms"] = (long)duration.TotalMilliseconds;
        }

        var metadata = new JsonObject
        {
            ["artist_name"] = track.Artist,
            ["track_name"] = track.Title,
            ["additional_info"] = info,
        };
        if (track.Album is not null)
        {
            metadata["release_name"] = track.Album;
        }

        return metadata;
    }

    private async Task SubmitAsync(
        string token,
        string type,
        IReadOnlyList<JsonObject> payload,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "1/submit-listens")
        {
            Content = new StringContent(
                new JsonObject { ["listen_type"] = type, ["payload"] = new JsonArray(payload.ToArray<JsonNode?>()) }
                    .ToJsonString(),
                System.Text.Encoding.UTF8,
                "application/json"),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Token", token);
        await SendAsync(request, cancellationToken).ConfigureAwait(false);
    }

    private async Task<JsonNode> GetAsync(string path, string token, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Token", token);
        using var response = await SendAsync(request, cancellationToken).ConfigureAwait(false);
        var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        return JsonNode.Parse(body) ?? throw new JsonException("ListenBrainz answered with nothing.");
    }

    private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            var status = response.StatusCode;
            response.Dispose();
            throw new ListenBrainzException(status);
        }

        return response;
    }
}

/// <param name="Items">What the page held that is of use; <paramref name="Read"/> counts all it held.</param>
/// <param name="IsLast">The page was short of a full one, so there is nothing after it.</param>
/// <param name="Next">Where a page of listens goes on: the oldest time in it, which is not part of the next.</param>
internal sealed record Page<TItem>(IReadOnlyList<TItem> Items, int Read, bool IsLast, DateTimeOffset? Next);

/// <summary>ListenBrainz refused or failed a request. Its words are not kept: a token may be in them.</summary>
internal sealed class ListenBrainzException(HttpStatusCode status)
    : Exception($"ListenBrainz answered {(int)status}.")
{
    public HttpStatusCode Status { get; } = status;

    /// <summary>Asking again unchanged cannot help: the request itself was refused.</summary>
    public bool IsRefusal => Status is HttpStatusCode.BadRequest;
}
