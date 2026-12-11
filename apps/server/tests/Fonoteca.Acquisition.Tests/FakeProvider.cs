using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Fonoteca.Acquisition.Download;
using Fonoteca.Sdk.Downloads;

namespace Fonoteca.Acquisition.Tests;

/// <summary>A provider speaking contract v1, in memory.</summary>
internal sealed class FakeProvider : HttpMessageHandler
{
    public const string Token = "secret";
    public const string DownloadId = "d1";

    public Dictionary<string, OfferedAlbum> Albums { get; } = new() { [Albums1.Abbey.Id] = Albums1.Abbey };

    /// <summary>The bytes of each track, by id.</summary>
    public Dictionary<string, byte[]> Audio { get; } = new() { ["t1"] = [1, 2, 3], ["t2"] = [4, 5, 6, 7] };

    /// <summary>What the status says; null is every track ready as a flac.</summary>
    public Func<int, string>? State { get; set; }

    public Func<string, PreparedTrackBody>? Track { get; set; }

    /// <summary>Said by the provider about itself; non-null makes it unable to download.</summary>
    public string? Problem { get; set; }

    /// <summary>Tracks whose body is shorter than the length the provider announced.</summary>
    public HashSet<string> Truncated { get; } = [];

    /// <summary>Tracks the status calls ready and the provider then answers 404 for.</summary>
    public HashSet<string> Unserved { get; } = [];

    /// <summary>Makes a search fail, as a provider that is down does.</summary>
    public bool SearchFails { get; set; }

    public int Searches { get; private set; }
    public int Starts { get; private set; }
    public int Forgets { get; private set; }
    public int Polls { get; private set; }
    public bool SawWrongToken { get; private set; }

    internal sealed record PreparedTrackBody(string Id, string State, string? Reason, string? Extension, long? SizeBytes);

    /// <summary>The body of each request to start a download, as the provider received it.</summary>
    public List<string> StartBodies { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (request.Headers.Authorization is not { Scheme: "Bearer", Parameter: Token })
        {
            SawWrongToken = true;
            return Refusal(HttpStatusCode.Unauthorized, "Bad token");
        }

        var path = request.RequestUri!.AbsolutePath;
        var parts = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (request.Method == HttpMethod.Post && request.Content is not null)
        {
            StartBodies.Add(await request.Content.ReadAsStringAsync(cancellationToken));
        }

        return Answer(request.Method, parts, request.RequestUri.Query);
    }

    private HttpResponseMessage Answer(HttpMethod method, string[] parts, string query)
    {
        if (method == HttpMethod.Get && parts is ["v1", "provider"])
        {
            return Json(new ProviderInfo("qobuz", "Qobuz", "1", true, true, Problem is null, Problem));
        }

        if (method == HttpMethod.Get && parts is ["v1", "albums"])
        {
            Searches++;
            if (SearchFails)
            {
                return Refusal(HttpStatusCode.ServiceUnavailable, "Down for the night");
            }

            return Json(Albums.Values.Select(album => new OfferedAlbumSummary(album.Id, album.Title, album.Artist, 1969, album.TrackCount, null, album.Quality)));
        }

        if (method == HttpMethod.Get && parts is ["v1", "albums", var albumId])
        {
            return Albums.TryGetValue(Uri.UnescapeDataString(albumId), out var album) ? Json(album) : Refusal(HttpStatusCode.NotFound, "No such album");
        }

        if (method == HttpMethod.Post && parts is ["v1", "downloads"])
        {
            Starts++;
            return Json(new { id = DownloadId });
        }

        if (method == HttpMethod.Get && parts is ["v1", "downloads", _])
        {
            return Json(Status(Polls++));
        }

        if (method == HttpMethod.Delete && parts is ["v1", "downloads", _])
        {
            Forgets++;
            return new HttpResponseMessage(HttpStatusCode.NoContent);
        }

        if (method == HttpMethod.Get && parts is ["v1", "downloads", _, "tracks", var trackId])
        {
            return !Unserved.Contains(trackId) && Audio.TryGetValue(trackId, out var bytes) ? Bytes(trackId, bytes) : Refusal(HttpStatusCode.NotFound, "Not on offer");
        }

        return Refusal(HttpStatusCode.NotFound, "No such route");
    }

    private object Status(int poll)
    {
        var state = State?.Invoke(poll) ?? "ready";
        var tracks = Audio.Keys.Select(id => Track?.Invoke(id) ?? new PreparedTrackBody(id, "ready", null, "flac", Audio[id].Length));
        return new { state, progress = state == "ready" ? 1 : 0.5, message = (string?)null, tracks };
    }

    private HttpResponseMessage Bytes(string trackId, byte[] bytes)
    {
        var body = Truncated.Contains(trackId) ? bytes[..^1] : bytes;
        var content = new ByteArrayContent(body);
        content.Headers.ContentType = new MediaTypeHeaderValue("audio/flac");
        content.Headers.ContentLength = bytes.Length;
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
    }

    private static HttpResponseMessage Json<T>(T value) =>
        new(HttpStatusCode.OK) { Content = JsonContent.Create(value, options: new JsonSerializerOptions(JsonSerializerDefaults.Web)) };

    private static HttpResponseMessage Refusal(HttpStatusCode status, string detail) =>
        new(status) { Content = JsonContent.Create(new { detail }, mediaType: new MediaTypeHeaderValue("application/problem+json")) };
}

internal static class Albums1
{
    public static readonly OfferedAlbum Abbey = new(
        "al-1",
        "Abbey Road",
        "The Beatles",
        ["The Beatles"],
        "1969-09-26",
        "album",
        null,
        "0602547670274",
        2,
        1,
        null,
        new OfferedQuality(true, 16, 44100, "flac"),
        [
            new OfferedTrack("t1", 1, 1, "Come Together", null, null, null, null, 259000, true),
            new OfferedTrack("t2", 1, 2, "Something", null, null, null, null, 183000, true),
        ]);
}
