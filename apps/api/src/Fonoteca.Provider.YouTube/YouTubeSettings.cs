namespace Fonoteca.Provider.YouTube;

/// <summary>What this provider needs to speak to YouTube Music through yt-dlp.</summary>
public sealed class YouTubeSettings
{
    /// <summary>The yt-dlp binary: a name on PATH or a full path. yt-dlp finds deno and ffmpeg on PATH itself.</summary>
    public string YtDlpPath { get; init; } = "yt-dlp";

    /// <summary>Where a download's files wait for Fonoteca to fetch them. Survives a restart, so it is not a temp directory.</summary>
    public string WorkPath { get; init; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "fonoteca-provider-youtube");

    /// <summary>Least time between two tracks' requests to YouTube.</summary>
    public int TrackDelayMs { get; init; } = 2_000;

    /// <summary>How many albums a search resolves, each one a yt-dlp run.</summary>
    public int SearchAlbums { get; init; } = 8;
}
