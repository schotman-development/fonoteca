namespace Fonoteca.Library;

/// <summary>
/// The folders to keep music in and the programs that read it. A root's id is what accounts are
/// limited by, so it is stated rather than taken from its place in the list.
/// </summary>
public sealed class LibraryOptions
{
    public IList<RootOptions> Roots { get; } = [];

    /// <summary>
    /// Where the file manager moves what a person trashes. Outside every music root, or the scan would
    /// catalogue the trash; none set means nothing can be trashed.
    /// </summary>
    public string? TrashPath { get; set; }

    public string FfmpegPath { get; set; } = "ffmpeg";
    public string FfprobePath { get; set; } = "ffprobe";
    public string FpcalcPath { get; set; } = "fpcalc";

    /// <summary>The AcoustID application key, <c>Fonoteca:AcoustIdApiKey</c>; empty means the identify pass asks nothing.</summary>
    public string? AcoustIdApiKey { get; set; }

    internal string AcoustIdUrl { get; set; } = "https://api.acoustid.org/v2/";

    /// <summary>AcoustID allows three requests a second; this is the wait after each.</summary>
    internal TimeSpan AcoustIdInterval { get; set; } = TimeSpan.FromMilliseconds(340);

    /// <summary>How often a scan starts by itself; never again after the first where it is not set.</summary>
    public TimeSpan? ScanInterval { get; set; }

    /// <summary>How many files a scan reads before it saves the new ones among them.</summary>
    internal int CheckpointFiles { get; set; } = 500;

    /// <summary>
    /// How many changed rows a write holds before it saves them: the change tracker keeps a snapshot
    /// of each, which for a whole library at once was a gigabyte at 100,000 songs.
    /// </summary>
    internal int SaveBatchRows { get; set; } = 2000;
}

public sealed class RootOptions
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Path { get; set; } = "";
}
