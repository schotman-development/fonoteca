using System.Text.Json;
using System.Text.Json.Serialization;

namespace Fonoteca.Acquisition.Download;

// Contract v1 as docs/download-providers.md states it: the one thing a provider and this module
// agree on, so what it names is the module's vocabulary as well.

/// <summary>What a provider says of itself: <c>GET /v1/provider</c>.</summary>
public sealed record ProviderInfo(
    string Id,
    string Name,
    string Version,
    bool DescribesAlbums,
    bool Configured,
    bool CanDownload,
    string? Problem = null);

/// <summary>What a provider claims the audio is: a ceiling, never a measurement.</summary>
public sealed record OfferedQuality(
    bool Lossless,
    int? BitDepth = null,
    double? SampleRateHz = null,
    string? Codec = null,
    int? BitrateKbps = null);

public sealed record OfferedAlbumSummary(
    string Id,
    string Title,
    string? Artist,
    int? Year,
    int? TrackCount,
    string? CoverUrl,
    OfferedQuality Quality);

public sealed record OfferedAlbum(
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
    OfferedQuality Quality,
    IReadOnlyList<OfferedTrack> Tracks);

public sealed record OfferedTrack(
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

internal sealed record StartDownloadBody(string AlbumId, IReadOnlyList<string>? TrackIds);

internal sealed record DownloadStarted(string Id);

internal sealed record PreparationStatus(
    string State,
    double Progress,
    string? Message,
    IReadOnlyList<PreparedTrack> Tracks);

internal sealed record PreparedTrack(string Id, string State, string? Reason, string? Extension, long? SizeBytes);

internal static class PreparationStates
{
    public const string Ready = "ready";
    public const string Failed = "failed";
    public const string Preparing = "preparing";
}

internal static class PreparedTrackStates
{
    public const string Ready = "ready";
    public const string Skipped = "skipped";
}

internal static class ProviderRoutes
{
    public const string Provider = "/v1/provider";
    public const string Albums = "/v1/albums";
    public const string Downloads = "/v1/downloads";

    public static string Album(string id) => $"{Albums}/{Uri.EscapeDataString(id)}";

    public static string Download(string id) => $"{Downloads}/{Uri.EscapeDataString(id)}";

    public static string Track(string downloadId, string trackId) =>
        $"{Download(downloadId)}/tracks/{Uri.EscapeDataString(trackId)}";
}

internal static class ProviderJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        NumberHandling = JsonNumberHandling.Strict,
    };
}
