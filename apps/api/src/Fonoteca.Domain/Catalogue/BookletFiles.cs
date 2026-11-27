using System.Text.RegularExpressions;

namespace Fonoteca.Domain.Catalogue;

/// <summary>What kind of thing a file beside an album's music is, as a client offers it.</summary>
public enum BookletKind
{
    /// <summary>A document of pages.</summary>
    Booklet,

    /// <summary>A document of pages that is the words of an opera or a song cycle.</summary>
    Libretto,

    /// <summary>One picture: a back cover, an inlay, a disc, a leaflet page.</summary>
    Artwork,
}

/// <summary>One file of an album's folder a client may show as a booklet.</summary>
public sealed record FolderBooklet(string Path, string Name, BookletKind Kind, string MediaType);

/// <summary>
/// Which files in an album's folder are its booklets, and what each is called.
/// </summary>
/// <remarks>
/// A PDF is a document; a raster image is a picture. The album's own sleeve
/// (<c>cover</c>, <c>folder</c>, <c>front</c>) and the artist's pictures are
/// not booklets, and neither is a thumbnail's worth of anything else this
/// application writes beside the tracks. Order is the folder's names in
/// natural order, so <c>booklet-2</c> comes before <c>booklet-10</c>.
/// </remarks>
public static partial class BookletFiles
{
    private const int NumberWidth = 10;

    private const string PdfMediaType = "application/pdf";

    private static readonly Dictionary<string, string> Extensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ["pdf"] = PdfMediaType,
        ["jpg"] = "image/jpeg",
        ["jpeg"] = "image/jpeg",
        ["png"] = "image/png",
        ["webp"] = "image/webp",
    };

    /// <summary>File names, without the extension, that are the sleeve or the artist's and not a booklet.</summary>
    private static readonly HashSet<string> NotBooklets = new(StringComparer.OrdinalIgnoreCase)
    {
        "cover", "folder", "front", "albumart", "albumartsmall", "albumartlarge", "thumb",
        "artist", "backdrop", "logo", "fanart", "poster", "banner",
    };

    /// <summary>The file's description, or null where it is no booklet.</summary>
    /// <param name="path">Library-relative, forward slashes.</param>
    public static FolderBooklet? Of(string path)
    {
        var name = System.IO.Path.GetFileNameWithoutExtension(path);
        var extension = System.IO.Path.GetExtension(path);

        if (name.Length == 0 || extension.Length < 2) return null;
        if (!Extensions.TryGetValue(extension[1..], out var mediaType)) return null;
        if (NotBooklets.Contains(name) || name.StartsWith('.')) return null;

        var kind = mediaType != PdfMediaType
            ? BookletKind.Artwork
            : name.Contains("libretto", StringComparison.OrdinalIgnoreCase) ? BookletKind.Libretto : BookletKind.Booklet;

        return new FolderBooklet(path, name, kind, mediaType);
    }

    public static bool IsPdf(FolderBooklet file) => file.MediaType == PdfMediaType;

    /// <summary>The folder's booklets in the order a person turns them.</summary>
    public static IReadOnlyList<FolderBooklet> In(IEnumerable<string> paths) =>
    [
        .. paths
            .Select(Of)
            .OfType<FolderBooklet>()
            .OrderBy(file => NaturalKey(file.Path), StringComparer.OrdinalIgnoreCase),
    ];

    /// <summary>The path with each number padded to a fixed width, so that ordinary string order reads <c>2</c> before <c>10</c>.</summary>
    private static string NaturalKey(string path) =>
        Numbers().Replace(path, match => match.Value.PadLeft(NumberWidth, '0'));

    [GeneratedRegex(@"\d+")]
    private static partial Regex Numbers();
}
