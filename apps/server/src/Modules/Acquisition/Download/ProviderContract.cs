using System.Text.Json;
using System.Text.Json.Serialization;

namespace Fonoteca.Acquisition.Download;

// What goes over the wire to an HTTP provider; the records it answers are the Sdk's.

internal sealed record StartDownloadBody(string AlbumId, IReadOnlyList<string>? TrackIds);

internal sealed record DownloadStarted(string Id);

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
