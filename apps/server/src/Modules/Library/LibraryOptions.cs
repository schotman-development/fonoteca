namespace Fonoteca.Library;

/// <summary>
/// The folders to keep music in and the programs that read it. A root's id is what accounts are
/// limited by, so it is stated rather than taken from its place in the list.
/// </summary>
public sealed class LibraryOptions
{
    public IList<RootOptions> Roots { get; } = [];
    public string FfmpegPath { get; set; } = "ffmpeg";
    public string FfprobePath { get; set; } = "ffprobe";

    /// <summary>How often a scan starts by itself; never again after the first where it is not set.</summary>
    public TimeSpan? ScanInterval { get; set; }

    /// <summary>How many files a scan reads before it saves the new ones among them.</summary>
    internal int CheckpointFiles { get; set; } = 500;
}

public sealed class RootOptions
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Path { get; set; } = "";
}
