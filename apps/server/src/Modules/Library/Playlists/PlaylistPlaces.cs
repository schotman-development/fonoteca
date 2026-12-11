namespace Fonoteca.Library.Playlists;

/// <summary>Where a song lies: its music root and its path under it.</summary>
internal readonly record struct SongPlace(int RootId, string Path);

/// <summary>
/// Where the playlist files are and how a line of one names a file. Lines are paths relative to the
/// playlist, so that a playlist works wherever the music goes; absolute ones are read too, where they
/// lie in a music root.
/// </summary>
internal sealed class PlaylistPlaces(IReadOnlyList<RootOptions> roots)
{
    public const string Folder = "Playlists";

    /// <summary>The first music root's playlist folder; null where there is no root.</summary>
    public string? FolderPath => roots.Count == 0 ? null : Path.Combine(roots[0].Path, Folder);

    public static string ShownPath(string fileName) => $"{Folder}/{fileName}";

    /// <summary>The place a line names, or null for a stream, a file outside every root or text no path could be.</summary>
    public SongPlace? Resolve(string location)
    {
        var text = location.Trim();
        if (FolderPath is null || text.Contains('\0'))
        {
            return null;
        }

        if (text.StartsWith("file://", StringComparison.OrdinalIgnoreCase))
        {
            if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) || !uri.IsFile)
            {
                return null;
            }

            text = uri.LocalPath;
        }
        else if (text.Contains("://", StringComparison.Ordinal))
        {
            return null;
        }

        var full = Path.GetFullPath(text.Replace('\\', '/'), FolderPath);
        foreach (var root in roots)
        {
            var top = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root.Path)) + "/";
            if (full.StartsWith(top, StringComparison.Ordinal))
            {
                return new SongPlace(root.Id, full[top.Length..]);
            }
        }

        return null;
    }

    /// <summary>The line that names this place from the playlist folder.</summary>
    public string Locate(SongPlace place)
    {
        var root = roots.First(each => each.Id == place.RootId);
        return Path.GetRelativePath(FolderPath!, Path.Combine(root.Path, place.Path)).Replace('\\', '/');
    }
}
