namespace Fonoteca.Acquisition.Download;

/// <summary>Puts the files of a replaced album outside the music roots.</summary>
internal static class Replacement
{
    private const string DoneMarker = ".archived";

    /// <summary>
    /// Archives once per job. A re-run of a job that was filing must not archive again: the new files
    /// may already sit under names the old ones had, and would be archived in their place.
    /// </summary>
    public static void ArchiveOnce(ReplacedAlbum replaced, IReadOnlyList<RootFolder> roots, string archiveFolder)
    {
        var marker = Path.Combine(archiveFolder, DoneMarker);
        if (File.Exists(marker))
        {
            return;
        }

        Archive(replaced, roots, archiveFolder);
        Directory.CreateDirectory(archiveFolder);
        File.WriteAllBytes(marker, []);
    }

    /// <summary>
    /// Moves each file to <c>archive/root id/path</c>. A file that is gone is skipped, so a restart after
    /// some moved carries on. A path that would leave its root is refused: the library's paths are
    /// believed, but this moves files.
    /// </summary>
    public static void Archive(ReplacedAlbum replaced, IReadOnlyList<RootFolder> roots, string archiveFolder)
    {
        foreach (var file in replaced.Files)
        {
            var root = roots.FirstOrDefault(candidate => candidate.Id == file.RootId)
                ?? throw new InvalidOperationException($"The music root {file.RootId} of a file being replaced is no longer configured.");
            var rootPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root.Path));
            var from = Path.GetFullPath(Path.Combine(rootPath, file.Path));
            if (!from.StartsWith(rootPath + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"The path '{file.Path}' leaves its music root.");
            }

            if (!File.Exists(from))
            {
                continue;
            }

            var to = Path.Combine(archiveFolder, file.RootId.ToString(System.Globalization.CultureInfo.InvariantCulture), file.Path);
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.Move(from, to, overwrite: true);
        }
    }
}
