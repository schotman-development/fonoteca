using System.Text.RegularExpressions;

namespace Fonoteca.Library.Scan;

/// <summary>Paths under a root: forward slashes, "" for the root itself.</summary>
internal static partial class LibraryPath
{
    public static string ParentOf(string path) =>
        path.LastIndexOf('/') is var slash and >= 0 ? path[..slash] : "";

    public static string NameOf(string path) => path[(path.LastIndexOf('/') + 1)..];

    /// <summary>The directory an album's files count as lying in: a disc's subfolder is its parent's.</summary>
    public static string AlbumDirectoryOf(string directory) =>
        directory.Length > 0 && DiscFolder().IsMatch(NameOf(directory)) ? ParentOf(directory) : directory;

    public static bool IsUnder(string path, string directory) =>
        directory.Length == 0 || path.StartsWith(directory + "/", StringComparison.Ordinal);

    /// <summary>The deepest directory holding every one of these directories.</summary>
    public static string CommonDirectory(IEnumerable<string> directories) =>
        directories.Aggregate((common, next) =>
        {
            while (common.Length > 0 && next != common && !IsUnder(next, common))
            {
                common = ParentOf(common);
            }

            return common;
        });

    [GeneratedRegex(@"^(cd|disc|disk)[ ._-]*\d+\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DiscFolder();
}
