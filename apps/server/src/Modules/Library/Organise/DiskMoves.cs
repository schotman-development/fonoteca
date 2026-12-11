namespace Fonoteca.Library.Organise;

/// <summary>Moving a file or a folder without ever replacing what is at the other end.</summary>
internal static class DiskMoves
{
    public static bool Exists(string path) => File.Exists(path) || Directory.Exists(path);

    /// <summary>A file lies in a folder that exists, and nothing lies at the destination.</summary>
    /// <exception cref="IOException">The destination is taken, or a folder cannot cross to another disk.</exception>
    public static void Move(string from, string to)
    {
        if (Exists(to))
        {
            throw new IOException("Something is already there");
        }

        Directory.CreateDirectory(Path.GetDirectoryName(to)!);
        if (Directory.Exists(from))
        {
            Directory.Move(from, to);
        }
        else
        {
            File.Move(from, to);
        }
    }

    /// <summary>
    /// The place under the root, or null where it is not under it by name or lies behind a link to a
    /// directory: a link inside the library can lead anywhere on the disk, and a name check cannot see it.
    /// </summary>
    public static string? Resolve(string root, string relative)
    {
        var full = Path.GetFullPath(Path.Combine(root, relative));
        var rootFull = Path.GetFullPath(root);
        if (!full.StartsWith(rootFull + Path.DirectorySeparatorChar, StringComparison.Ordinal))
        {
            return null;
        }

        var walked = rootFull;
        foreach (var part in Path.GetRelativePath(rootFull, Path.GetDirectoryName(full)!).Split(Path.DirectorySeparatorChar).Where(part => part != "."))
        {
            walked = Path.Combine(walked, part);
            if (new DirectoryInfo(walked).LinkTarget is not null)
            {
                return null;
            }
        }

        return full;
    }
}
