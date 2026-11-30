using System.Text.Json;

namespace Fonoteca.Download.Contract;

/// <summary>What a provider says about itself: <c>GET /v1/provider</c>.</summary>
/// <param name="DescribesAlbums">
/// Whether its album description is an authority (a shop, ADR 0011) or a guess
/// (a video site, a torrent name). Decides whether a download is filed under
/// what it says or lands for the passes to identify.
/// </param>
/// <param name="Problem">Why it cannot work right now, in words for a person; null when it can.</param>
public sealed record ProviderInfo(
    string Id,
    string Name,
    string Version,
    bool DescribesAlbums,
    bool Configured,
    bool CanDownload,
    string? Problem = null);

/// <summary>
/// What a provider claims the audio is. A ceiling, never a measurement: the
/// replacement decision is made on what arrives and is probed.
/// </summary>
public sealed record OfferedQualityBody(
    bool Lossless,
    int? BitDepth = null,
    double? SampleRateHz = null,
    string? Codec = null,
    int? BitrateKbps = null);

public sealed record AlbumSummaryBody(
    string Id,
    string Title,
    string? Artist,
    int? Year,
    int? TrackCount,
    string? CoverUrl,
    OfferedQualityBody Quality);

public sealed record AlbumBody(
    string Id,
    string Title,
    string? Artist,
    IReadOnlyList<string> Artists,
    string? ReleaseDate,
    string? ReleaseType,
    string? Label,
    string? Barcode,
    int TrackCount,
    int DiscCount,
    string? CoverUrl,
    OfferedQualityBody Quality,
    IReadOnlyList<TrackBody> Tracks);

public sealed record TrackBody(
    string Id,
    int Disc,
    int Position,
    string Title,
    string? Performer,
    string? Performers,
    string? Composer,
    string? Isrc,
    long? DurationMs,
    bool Available);

/// <summary>
/// <c>POST /v1/downloads</c>. Null <paramref name="TrackIds"/> is the whole album.
/// </summary>
public sealed record StartDownloadBody(string AlbumId, IReadOnlyList<string>? TrackIds = null);

public sealed record DownloadStarted(string Id);

public static class DownloadStates
{
    public const string Preparing = "preparing";
    public const string Ready = "ready";
    public const string Failed = "failed";
}

public static class TrackStates
{
    public const string Ready = "ready";
    public const string Skipped = "skipped";
    public const string Failed = "failed";
}

/// <summary>
/// <c>GET /v1/downloads/{id}</c>: how far the provider's own preparation is.
/// </summary>
/// <param name="State"><see cref="DownloadStates"/>; only <c>ready</c> allows fetching bytes.</param>
/// <param name="Progress">0 to 1, the provider's preparation (a torrent's completion).</param>
public sealed record DownloadStatusBody(
    string State,
    double Progress,
    string? Message,
    IReadOnlyList<DownloadTrackBody> Tracks);

/// <param name="Extension">Without the dot: "flac", "opus"…; Fonoteca refuses any it does not catalogue.</param>
/// <param name="Quality">What the provider actually served, where it knows (Qobuz does).</param>
public sealed record DownloadTrackBody(
    string Id,
    string State,
    string? Reason,
    string? Extension,
    long? SizeBytes,
    OfferedQualityBody? Quality);

public static class ContractJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.Strict,
    };
}

/// <summary>The route and header names, written once.</summary>
public static class ContractRoutes
{
    public const string Provider = "/v1/provider";
    public const string Albums = "/v1/albums";
    public const string Downloads = "/v1/downloads";

    public static string Album(string id) => $"{Albums}/{Uri.EscapeDataString(id)}";

    public static string Download(string id) => $"{Downloads}/{Uri.EscapeDataString(id)}";

    public static string Track(string downloadId, string trackId) =>
        $"{Download(downloadId)}/tracks/{Uri.EscapeDataString(trackId)}";
}
