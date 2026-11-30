using System.Globalization;
using System.Text.RegularExpressions;

namespace Fonoteca.Provider.Torrent;

/// <summary>One audio file of a torrent, as a track of the album it makes.</summary>
internal sealed record TorrentTrack(string Id, string Path, long SizeBytes, string Extension, int Disc, int Position, string Title);

/// <summary>
/// Which of a torrent's files are tracks, in what order, under which ids.
/// </summary>
/// <remarks>
/// The id is the file's place among the torrent's audio files sorted by path,
/// so the <c>.torrent</c> file and the client, which list the same files in
/// their own orders, agree on it without either telling the other.
/// </remarks>
internal static partial class TorrentTracks
{
    private static readonly HashSet<string> AudioExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        "flac", "mp3", "m4a", "ogg", "opus", "wav", "aiff", "aif", "alac", "ape", "wv", "tta",
    };

    public static IReadOnlyList<TorrentTrack> Of(IEnumerable<TorrentFile> files)
    {
        var audio = files
            .Select(file => (Path: file.Name.Replace('\\', '/'), file.SizeBytes))
            .Where(file => AudioExtensions.Contains(ExtensionOf(file.Path)))
            .OrderBy(file => file.Path, StringComparer.Ordinal)
            .ToList();

        var tracks = audio.Select((file, index) => Track(file.Path, file.SizeBytes, index)).ToList();

        return SeatedOnce(tracks);
    }

    /// <summary>Two files claiming one place on one disc (a "01 a" and a "01 b") are not both that track: the later one takes the next free place.</summary>
    private static List<TorrentTrack> SeatedOnce(List<TorrentTrack> tracks)
    {
        var taken = new HashSet<(int Disc, int Position)>();

        return [.. tracks.Select(track =>
        {
            var position = track.Position;

            while (!taken.Add((track.Disc, position))) position++;

            return track with { Position = position };
        })];
    }

    public static string ExtensionOf(string path) => System.IO.Path.GetExtension(path).TrimStart('.').ToLowerInvariant();

    private static TorrentTrack Track(string path, long size, int index)
    {
        var segments = path.Split('/');
        var stem = System.IO.Path.GetFileNameWithoutExtension(segments[^1]);

        var disc = segments[..^1].Select(DiscOf).LastOrDefault(found => found is not null) ?? 1;
        var numbered = Numbered().Match(stem);

        // "1-05 Title" is disc 1, track 5; "05 Title" is track 5 of whatever disc its folder says.
        var position = numbered.Success ? int.Parse(numbered.Groups["track"].Value, CultureInfo.InvariantCulture) : index + 1;

        if (numbered.Groups["disc"].Success) disc = int.Parse(numbered.Groups["disc"].Value, CultureInfo.InvariantCulture);

        var title = numbered.Success ? stem[numbered.Length..] : stem;

        // Disc and position start at one, whatever a folder or a file name says.
        return new TorrentTrack($"t{index}", path, size, ExtensionOf(path), Math.Max(disc, 1), Math.Max(position, 1), title.Trim().Length > 0 ? title.Trim() : stem);
    }

    private static int? DiscOf(string segment) =>
        Disc().Match(segment) is { Success: true } match ? int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) : null;

    [GeneratedRegex(@"^(?:(?<disc>\d{1,2})-)?(?<track>\d{1,3})(?:\s*[.\-_)]\s*|\s+)", RegexOptions.CultureInvariant)]
    private static partial Regex Numbered();

    [GeneratedRegex(@"^(?:cd|disc|disk)\s*0*(\d{1,2})\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Disc();
}
