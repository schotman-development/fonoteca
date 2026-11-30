using System.Text.Json;
using System.Text.RegularExpressions;
using Fonoteca.Download.Contract;

namespace Fonoteca.Provider.YouTube;

/// <summary>
/// What yt-dlp's <c>--flat-playlist -J</c> says about a YouTube Music search or
/// album, as the contract states it. Pure: the JSON in, the shapes out.
/// </summary>
/// <remarks>
/// YouTube Music has no album facts beyond a title, a track list in order and,
/// per video, the channel that uploaded it. So there is no year, label or
/// barcode here, the artist is the channel most of the tracks come from, and
/// the provider says it does not describe albums: the passes decide.
/// </remarks>
internal static partial class YouTubeAlbums
{
    private const string BrowsePrefix = "MPREb_";

    private static readonly string[] UnavailableTitles = ["[Private video]", "[Deleted video]"];

    /// <summary>A browse or video id. Also the only thing that may become a path segment or part of a URL.</summary>
    // \z, not $: $ also matches before a final newline, which would reach yt-dlp inside a URL.
    [GeneratedRegex(@"^[A-Za-z0-9_-]{1,64}\z")]
    public static partial Regex Id();

    [GeneratedRegex(@"^(Album|Single|EP) - ", RegexOptions.IgnoreCase)]
    private static partial Regex KindPrefix();

    public static string AlbumUrl(string albumId) => $"https://music.youtube.com/browse/{albumId}";

    public static string TrackUrl(string trackId) => $"https://music.youtube.com/watch?v={trackId}";

    public static string SearchUrl(string query) =>
        $"https://music.youtube.com/search?q={Uri.EscapeDataString(query)}#albums";

    public static IReadOnlyList<string> AlbumIds(string searchJson)
    {
        using var document = Parse(searchJson);

        if (document is null || Entries(document.RootElement) is not { } entries) return [];

        return
        [
            .. entries.EnumerateArray()
                .Select(entry => Text(entry, "id"))
                .OfType<string>()
                .Where(id => id.StartsWith(BrowsePrefix, StringComparison.Ordinal) && Id().IsMatch(id)),
        ];
    }

    public static AlbumBody? Album(string albumId, string albumJson)
    {
        using var document = Parse(albumJson);

        if (document is null) return null;

        var root = document.RootElement;

        if (Text(root, "title") is not { } rawTitle || Entries(root) is not { } entries) return null;

        var kind = KindPrefix().Match(rawTitle);
        var title = kind.Success ? rawTitle[kind.Length..] : rawTitle;

        var rows = entries.EnumerateArray()
            .Select(entry => (Id: Text(entry, "id"), Title: Text(entry, "title"), Channel: Channel(entry), Entry: entry))
            .Where(row => row.Id is not null && row.Title is not null && Id().IsMatch(row.Id))
            .ToList();

        var artist = rows
            .Where(row => row.Channel is not null)
            .GroupBy(row => row.Channel)
            .OrderByDescending(group => group.Count())
            .Select(group => group.Key)
            .FirstOrDefault();

        var tracks = rows
            .Select((row, index) => new TrackBody(
                row.Id!,
                1,
                index + 1,
                row.Title!,
                row.Channel,
                null,
                null,
                null,
                row.Entry.TryGetProperty("duration", out var seconds) && seconds.ValueKind == JsonValueKind.Number
                    ? (long)(seconds.GetDouble() * 1000)
                    : null,
                !UnavailableTitles.Contains(row.Title)))
            .ToList();

        return new AlbumBody(
            albumId,
            title,
            artist,
            artist is null ? [] : [artist],
            null,
            kind.Success ? kind.Groups[1].Value.ToLowerInvariant() : null,
            null,
            null,
            tracks.Count,
            1,
            Cover(root),
            Claimed,
            tracks);
    }

    public static AlbumSummaryBody Summary(AlbumBody album) =>
        new(album.Id, album.Title, album.Artist, null, album.TrackCount, album.CoverUrl, album.Quality);

    /// <summary>
    /// What YouTube Music serves: Opus at about 130 kbit/s or AAC at 128, kept as it
    /// came. A claim: the files are probed when they arrive.
    /// </summary>
    public static OfferedQualityBody Claimed { get; } = new(false, null, 48_000, "opus", 130);

    /// <summary>yt-dlp's output is not ours to trust: anything that is not a JSON object is "no answer".</summary>
    private static JsonDocument? Parse(string json)
    {
        try
        {
            var document = JsonDocument.Parse(json);

            if (document.RootElement.ValueKind == JsonValueKind.Object) return document;

            document.Dispose();
            return null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static JsonElement? Entries(JsonElement root) =>
        root.TryGetProperty("entries", out var entries) && entries.ValueKind == JsonValueKind.Array ? entries : null;

    private static string? Cover(JsonElement root) =>
        root.TryGetProperty("thumbnails", out var thumbnails) && thumbnails.ValueKind == JsonValueKind.Array
            ? thumbnails.EnumerateArray()
                .OrderByDescending(thumbnail => thumbnail.TryGetProperty("width", out var width) && width.ValueKind == JsonValueKind.Number ? width.GetInt32() : 0)
                .Select(thumbnail => Text(thumbnail, "url"))
                .FirstOrDefault()
            : null;

    private static string? Channel(JsonElement entry) =>
        (Text(entry, "channel") ?? Text(entry, "uploader"))?.Replace(" - Topic", string.Empty, StringComparison.Ordinal);

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 } text
            ? text
            : null;
}
