using System.Text;

namespace Fonoteca.Library.Identify;

/// <summary>
/// Where a filed album's folder goes under its music root: <c>Artist/Album (Year)</c>, with <c>/Disc n</c> where
/// the release has several discs. The same layout the downloads use, kept here as a rule of its own because
/// modules do not see each other.
/// </summary>
public static class FilingLayout
{
    private const string UnknownArtist = "Unknown Artist";
    private const string UnknownAlbum = "Unknown Album";
    private const char Replacement = '_';
    private const int MaximumNameBytes = 200;
    private static readonly char[] Forbidden = ['<', '>', ':', '"', '/', '\\', '|', '?', '*'];

    public static string FolderFor(string? artist, string? album, int? year, int disc, int discCount)
    {
        var albumName = Name(album, UnknownAlbum) + (year is { } released ? $" ({released})" : "");
        var folder = $"{Name(artist, UnknownArtist)}/{albumName}";
        return discCount > 1 ? $"{folder}/Disc {disc}" : folder;
    }

    /// <summary>A name a file system holds: nothing it forbids, no dots or spaces at the end, cut to a size (ext4 allows 255 bytes).</summary>
    private static string Name(string? text, string fallback)
    {
        var cleaned = new StringBuilder();
        var bytes = 0;
        foreach (var rune in (text ?? "").Trim().EnumerateRunes().Where(rune => !Rune.IsControl(rune)))
        {
            bytes += rune.Utf8SequenceLength;
            if (bytes > MaximumNameBytes)
            {
                break;
            }

            cleaned.Append(rune.Value <= char.MaxValue && Forbidden.Contains((char)rune.Value) ? Replacement : rune.ToString());
        }

        var name = cleaned.ToString().TrimEnd('.', ' ');
        return name.Length == 0 || name.All(character => character == '.') ? fallback : name;
    }
}
