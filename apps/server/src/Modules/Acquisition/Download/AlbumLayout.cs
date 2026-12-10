using System.Text;
using Fonoteca.Sdk.Downloads;

namespace Fonoteca.Acquisition.Download;

/// <summary>Where in a music root an album's files go, and what each is called.</summary>
internal static class AlbumLayout
{
    /// <summary>ext4 allows 255 bytes in a name; a CJK title of 96 characters is 288.</summary>
    private const int MaximumNameBytes = 200;

    private const string UnknownArtist = "Unknown Artist";
    private const string UnknownAlbum = "Unknown Album";
    private const string UnknownTitle = "Untitled";
    private const char Replacement = '_';

    private static readonly HashSet<string> AudioExtensions =
    [
        "aac", "aif", "aiff", "ape", "dsf", "flac", "m4a", "mp3", "oga", "ogg", "opus", "wav", "wma",
    ];

    private static readonly char[] Forbidden = ['<', '>', ':', '"', '/', '\\', '|', '?', '*'];

    /// <summary>The extension as a file ends in it, or null where a provider named one that is not audio.</summary>
    public static string? AudioExtension(string? extension)
    {
        var bare = extension?.TrimStart('.').ToLowerInvariant();
        return bare is not null && AudioExtensions.Contains(bare) ? bare : null;
    }

    public static string ArtistFolder(OfferedAlbum album) => Name(album.Artist ?? (album.Artists.Count > 0 ? album.Artists[0] : null), UnknownArtist, MaximumNameBytes);

    public static string AlbumFolder(OfferedAlbum album) => Name(album.Title, UnknownAlbum, MaximumNameBytes);

    /// <summary>The disc shows only where the album has more than one.</summary>
    public static string TrackFile(OfferedTrack track, int discCount, string extension)
    {
        var number = discCount > 1 ? $"{track.Disc}-{track.Position:00}" : $"{track.Position:00}";
        var fixedBytes = Encoding.UTF8.GetByteCount($"{number} .{extension}");
        return $"{number} {Name(track.Title, UnknownTitle, MaximumNameBytes - fixedBytes)}.{extension}";
    }

    /// <summary>A name a file system holds: nothing it forbids, no dots or spaces at the end, cut to a size.</summary>
    private static string Name(string? text, string fallback, int maximumBytes)
    {
        var cleaned = new StringBuilder();
        foreach (var rune in (text ?? "").EnumerateRunes())
        {
            if (!Rune.IsControl(rune))
            {
                cleaned.Append(rune.Value <= char.MaxValue && Forbidden.Contains((char)rune.Value) ? Replacement : rune.ToString());
            }
        }

        var name = CutToBytes(cleaned.ToString().Trim(), maximumBytes).TrimEnd('.', ' ');
        return name.Length == 0 || name.All(character => character == '.') ? fallback : name;
    }

    private static string CutToBytes(string text, int maximumBytes)
    {
        var kept = new StringBuilder();
        var bytes = 0;
        foreach (var rune in text.EnumerateRunes())
        {
            bytes += rune.Utf8SequenceLength;
            if (bytes > maximumBytes)
            {
                break;
            }

            kept.Append(rune.ToString());
        }

        return kept.ToString();
    }
}
