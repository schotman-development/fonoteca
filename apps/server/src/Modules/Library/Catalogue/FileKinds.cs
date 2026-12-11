using System.Text.Json.Serialization;

namespace Fonoteca.Library.Catalogue;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum FileEntryKind
{
    Folder,
    Audio,
    Booklet,
    Cover,
    Image,
    Other,
}

/// <summary>What a file beside the music is, by its name alone, and how the catalogue calls it.</summary>
public static class FileKinds
{
    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
        { ".jpg", ".jpeg", ".png", ".webp", ".gif", ".bmp" };

    private static readonly HashSet<string> CoverNames = new(StringComparer.OrdinalIgnoreCase)
        { "cover", "folder", "front", "album", "albumart" };

    private const string BookletName = "booklet";

    /// <summary>A booklet is an image or a PDF whose name starts <c>booklet</c>; a cover an image named for one.</summary>
    public static FileEntryKind OfFileBeside(string fileName)
    {
        var extension = Path.GetExtension(fileName);
        var stem = Path.GetFileNameWithoutExtension(fileName);
        var isPicture = ImageExtensions.Contains(extension);
        if (stem.StartsWith(BookletName, StringComparison.OrdinalIgnoreCase)
            && (isPicture || extension.Equals(".pdf", StringComparison.OrdinalIgnoreCase)))
        {
            return FileEntryKind.Booklet;
        }

        return !isPicture ? FileEntryKind.Other
            : CoverNames.Contains(stem) ? FileEntryKind.Cover
            : FileEntryKind.Image;
    }

    /// <summary>
    /// What the catalogue says of an entry: <c>Recording · title</c>, or the performer where the song is
    /// billed to somebody other than the album's artist; <c>Booklet</c> and <c>Cover</c> for those; nothing
    /// for what it knows nothing of.
    /// </summary>
    public static string? Label(FileEntryKind kind, string? title, string? performer) =>
        kind switch
        {
            FileEntryKind.Audio => (performer ?? title) is { } named ? $"Recording · {named}" : "Recording",
            FileEntryKind.Booklet => "Booklet",
            FileEntryKind.Cover => "Cover",
            _ => null,
        };
}
