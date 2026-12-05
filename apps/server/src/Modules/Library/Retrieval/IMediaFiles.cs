using Fonoteca.Library.Browsing;

namespace Fonoteca.Library.Retrieval;

/// <summary>The bytes behind what the library lists.</summary>
public interface IMediaFiles
{
    Task<SongFile?> FindSongFileAsync(string songId, MusicScope scope, CancellationToken cancellationToken);

    /// <summary>
    /// The cover of a <c>coverArt</c> id, no side longer than <paramref name="size"/> pixels where
    /// one is given.
    /// </summary>
    Task<CoverImage?> FindCoverAsync(
        string coverId,
        int? size,
        MusicScope scope,
        CancellationToken cancellationToken);

    /// <summary>The words of the song by this artist under this title.</summary>
    Task<SongLyrics?> FindLyricsAsync(
        string? artist,
        string? title,
        MusicScope scope,
        CancellationToken cancellationToken);

    /// <summary>Every set of lyrics the song has, or null where there is no such song.</summary>
    Task<IReadOnlyList<LyricsTrack>?> FindSongLyricsAsync(
        string songId,
        MusicScope scope,
        CancellationToken cancellationToken);
}

/// <summary>
/// <see cref="FullPath"/> is absolute; <see cref="Suffix"/> has no dot. <see cref="Codec"/> is
/// named as ffprobe names it.
/// </summary>
public sealed record SongFile(
    string FullPath,
    string Suffix,
    string ContentType,
    int? BitRateKbps = null,
    TimeSpan? Duration = null)
{
    public string? Codec { get; init; }
    public string? Profile { get; init; }
    public int? Channels { get; init; }
    public int? SampleRate { get; init; }
    public int? BitDepth { get; init; }
}

/// <summary>
/// <see cref="ContentType"/> is that of a raster image: a cover comes out of a file anybody may
/// have tagged, and a type that can run script must not reach a browser.
/// </summary>
public sealed record CoverImage(byte[] Content, string ContentType, DateTimeOffset Changed);

/// <summary>The artist and title as the library has them, and the words as plain text.</summary>
public sealed record SongLyrics(string Artist, string Title, string Text);
