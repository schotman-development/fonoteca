using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Fonoteca.Api.Acquisition;
using Fonoteca.Download.Contract;

namespace Fonoteca.Integration.Tests;

/// <summary>
/// A download provider speaking contract v1 from memory, for tests that need a
/// provider's behaviour rather than any particular one's.
/// </summary>
/// <remarks>
/// Stateless like the Qobuz provider: a download id is <c>d:{albumId}</c>, so a
/// second host over the same fake answers for a download the first started —
/// which is what a restart of Fonoteca looks like from here.
/// </remarks>
internal sealed class FakeDownloadProvider(bool describesAlbums = true, string extension = "flac", string id = "fake") : HttpMessageHandler
{
    private readonly object _lock = new();
    private readonly List<string> _requests = [];

    public string Id => id;

    public Uri BaseAddress { get; } = new("http://fake.test/");

    public byte[] Audio { get; set; } = [1, 2, 3, 4];

    public IReadOnlyList<TrackBody> Tracks { get; set; } =
    [
        new("55", 1, 1, "The Chain", null, null, null, null, null, true),
        new("56", 1, 2, "Dreams", null, null, null, null, null, true),
    ];

    public OfferedQualityBody Quality { get; set; } = new(true, 16, 44_100);

    /// <summary>Track ids whose bytes the provider refuses as not on offer (404 and a reason).</summary>
    public HashSet<string> NotOffered { get; } = [];

    /// <summary>Albums by id, where a test needs more than the default <c>1</c> built from <see cref="Tracks"/>.</summary>
    public Dictionary<string, AlbumBody> Albums { get; } = [];

    /// <summary>Track ids whose bytes fail with a 503, as an outage would.</summary>
    public HashSet<string> Unavailable { get; } = [];

    /// <summary>Track ids whose request is refused for a reason that is not about the track (401).</summary>
    public HashSet<string> Rejected { get; } = [];

    /// <summary>While set, a download stays <c>preparing</c>.</summary>
    public bool Preparing { get; set; }

    /// <summary>A state to report for every download instead of the real one, e.g. one the contract does not have.</summary>
    public string? StateOverride { get; set; }

    /// <summary>A status to answer <c>POST /v1/downloads</c> with instead of starting one.</summary>
    public HttpStatusCode? StartStatus { get; set; }

    /// <summary>The id to answer a started download with instead of <c>d:{albumId}</c>.</summary>
    public string? DownloadId { get; set; }

    /// <summary>Thrown by every request, as Polly's open circuit is.</summary>
    public Exception? Throws { get; set; }

    /// <summary>The length a track claims, where it should not match what it sends.</summary>
    public long? ClaimedLength { get; set; }

    public IReadOnlyList<string> Requests
    {
        get
        {
            lock (_lock) return [.. _requests];
        }
    }

    public int Count(string method, string pathFragment) =>
        Requests.Count(request => request.StartsWith(method + " ", StringComparison.Ordinal)
            && request.Contains(pathFragment, StringComparison.Ordinal));

    public DownloadProviderClient Client() =>
        new(Id, new HttpClient(this, disposeHandler: false) { BaseAddress = BaseAddress },
            new HttpClient(this, disposeHandler: false) { BaseAddress = BaseAddress });

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var path = request.RequestUri!.AbsolutePath;

        lock (_lock) _requests.Add($"{request.Method} {path}");

        if (Throws is not null) throw Throws;

        var parts = path.Trim('/').Split('/').Select(Uri.UnescapeDataString).ToArray();

        // v1/provider
        if (parts is ["v1", "provider"])
        {
            return Json(new ProviderInfo(Id, "Fake", "1", describesAlbums, true, true));
        }

        if (parts is ["v1", "albums"])
        {
            return Json(new List<AlbumSummaryBody> { new("1", "Rumours", "Fleetwood Mac", 1977, Tracks.Count, null, Quality) });
        }

        if (parts is ["v1", "albums", var albumId])
        {
            return Album(albumId) is { } found ? Json(found) : new HttpResponseMessage(HttpStatusCode.NotFound);
        }

        if (parts is ["v1", "downloads"] && request.Method == HttpMethod.Post)
        {
            var body = await request.Content!.ReadFromJsonAsync<StartDownloadBody>(ContractJson.Options, cancellationToken);

            return StartStatus is { } refused
                ? Problem(refused, "boom")
                : Json(new DownloadStarted(DownloadId ?? $"d:{body!.AlbumId}"));
        }

        if (parts is ["v1", "downloads", _])
        {
            return request.Method == HttpMethod.Delete
                ? new HttpResponseMessage(HttpStatusCode.NoContent)
                : Json(Status(Album(parts[2].Split(':')[^1])?.Tracks ?? Tracks));
        }

        if (parts is ["v1", "downloads", _, "tracks", var trackId])
        {
            return Track(trackId);
        }

        return new HttpResponseMessage(HttpStatusCode.NotFound);
    }

    private AlbumBody? Album(string id) =>
        Albums.TryGetValue(id, out var configured) ? configured
        : id == "1" ? new("1", "Rumours", "Fleetwood Mac", ["Fleetwood Mac"], "1977-02-04", "album", null, null,
            Tracks.Count, 1, null, Quality, Tracks)
        : null;

    private DownloadStatusBody Status(IReadOnlyList<TrackBody> tracks) =>
        StateOverride is { } state
            ? new DownloadStatusBody(state, 1, null, [])
            : Preparing
            ? new DownloadStatusBody(DownloadStates.Preparing, 0.5, "Working.", [])
            : new DownloadStatusBody(
                DownloadStates.Ready, 1, null,
                [.. tracks.Select(track => new DownloadTrackBody(track.Id, TrackStates.Ready, null, extension, Audio.Length, Quality))]);

    private HttpResponseMessage Track(string trackId)
    {
        if (Rejected.Contains(trackId))
        {
            return Problem(HttpStatusCode.Unauthorized, "User authentication is required.");
        }

        if (Unavailable.Contains(trackId)) return Problem(HttpStatusCode.ServiceUnavailable, "Try later.");

        if (NotOffered.Contains(trackId)) return Problem(HttpStatusCode.NotFound, "TrackRestrictedByRights");

        var content = new ByteArrayContent(Audio);
        if (ClaimedLength is { } claimed) content.Headers.ContentLength = claimed;

        return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
    }

    private static HttpResponseMessage Json<T>(T value) =>
        new(HttpStatusCode.OK) { Content = JsonContent.Create(value, options: ContractJson.Options) };

    private static HttpResponseMessage Problem(HttpStatusCode status, string detail) =>
        new(status) { Content = new StringContent(JsonSerializer.Serialize(new { detail }), System.Text.Encoding.UTF8, "application/json") };
}
