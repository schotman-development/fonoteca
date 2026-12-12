namespace Fonoteca.Library.Scan;

/// <summary>
/// What lies under one root. Hidden entries (one dot, as in "..." an album's name can start with
/// more) and links to directories are passed over;
/// a directory that cannot be read is named, as its files are not known to be gone.
/// </summary>
internal static class FileWalker
{
    private static readonly HashSet<string> AudioSuffixes = new(StringComparer.OrdinalIgnoreCase)
    {
        ".aac", ".aif", ".aiff", ".ape", ".dsf", ".flac", ".m4a", ".mp3", ".oga", ".ogg", ".opus", ".wav", ".wma",
        ".wv",
    };

    private static readonly HashSet<string> ImageSuffixes = new(StringComparer.OrdinalIgnoreCase)
    {
        ".gif", ".jpeg", ".jpg", ".png", ".webp",
    };

    /// <summary>The names an image goes by, best first.</summary>
    private static readonly string[] CoverNames = ["cover", "folder", "front"];

    private const string ArtistImageName = "artist";

    public static WalkedRoot Walk(string root, CancellationToken cancellationToken)
    {
        var walked = new WalkedRoot();
        if (!Directory.Exists(root))
        {
            walked.Unread.Add("");
            return walked;
        }

        var pending = new Stack<string>([""]);
        while (pending.TryPop(out var folder))
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var images = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var entry in new DirectoryInfo(Path.Combine(root, folder)).EnumerateFileSystemInfos())
                {
                    var path = folder.Length == 0 ? entry.Name : folder + "/" + entry.Name;
                    if (entry.Name.StartsWith('.') && !entry.Name.StartsWith("..", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    if (entry is DirectoryInfo)
                    {
                        if (entry.LinkTarget is null)
                        {
                            pending.Push(path);
                        }
                    }
                    else if (Resolve((FileInfo)entry) is not { } file)
                    {
                        // There, with nothing to read for now: a link that leads nowhere, which
                        // may have been a folder, or a name that is not UTF-8.
                        walked.Unreachable.Add(path);
                    }
                    else if (AudioSuffixes.Contains(entry.Extension))
                    {
                        // An empty file or a pipe has nothing to read either.
                        if (file.Length > 0)
                        {
                            walked.Files.Add(new WalkedFile(path, file.Length, ToStored(file.LastWriteTimeUtc)));
                        }
                        else
                        {
                            walked.Unreachable.Add(path);
                        }
                    }
                    else if (ImageSuffixes.Contains(entry.Extension))
                    {
                        images.TryAdd(Path.GetFileNameWithoutExtension(entry.Name), path);
                    }
                }

                if (CoverNames.Select(images.GetValueOrDefault).FirstOrDefault(image => image is not null) is { } cover)
                {
                    walked.Covers[folder] = cover;
                }

                if (images.TryGetValue(ArtistImageName, out var portrait))
                {
                    walked.ArtistImages[folder] = portrait;
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                walked.Unread.Add(folder);
            }
        }

        return walked;
    }

    /// <summary>The file, or the one a link leads to; null where there is none to be had.</summary>
    private static FileInfo? Resolve(FileInfo entry)
    {
        try
        {
            var file = (FileInfo?)entry.ResolveLinkTarget(returnFinalTarget: true) ?? entry;
            return file.Exists || Directory.Exists(file.FullName) ? file : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>PostgreSQL keeps microseconds, so a finer time would never compare equal again.</summary>
    /// <summary>A time as the index keeps it: PostgreSQL holds microseconds, a file system 100 ns ticks.</summary>
    internal static DateTimeOffset ToStored(DateTime utc) =>
        new(utc.Ticks - (utc.Ticks % TimeSpan.TicksPerMicrosecond), TimeSpan.Zero);
}

/// <summary>Paths are under the root with forward slashes; the root itself is "".</summary>
internal sealed class WalkedRoot
{
    public List<WalkedFile> Files { get; } = [];
    public Dictionary<string, string> Covers { get; } = [];
    public Dictionary<string, string> ArtistImages { get; } = [];
    public List<string> Unread { get; } = [];
    public HashSet<string> Unreachable { get; } = [];
}

internal sealed record WalkedFile(string Path, long Size, DateTimeOffset Modified);
