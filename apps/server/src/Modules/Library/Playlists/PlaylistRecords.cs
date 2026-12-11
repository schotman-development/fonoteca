using Fonoteca.Library.Browsing;

namespace Fonoteca.Library.Playlists;

/// <param name="Path">Under the first music root, as shown: <c>Playlists/Soprano.m3u8</c>.</param>
/// <param name="SongCount">The songs the library holds; a line it does not is counted in <paramref name="MissingCount"/>.</param>
/// <param name="CoverIds">At most four, each a different album's.</param>
/// <param name="Owner">The account that made it, null for a playlist of the library's own: every account changes it.</param>
public sealed record PlaylistSummary(
    string Id,
    string Name,
    string Path,
    bool IsSmart,
    int SongCount,
    TimeSpan Duration,
    int MissingCount,
    DateTimeOffset Created,
    DateTimeOffset Changed,
    IReadOnlyList<string> CoverIds,
    string? Comment,
    string? Owner,
    bool IsPublic)
{
    public bool IsVisibleTo(string username) => IsPublic || IsChangeableBy(username);

    public bool IsChangeableBy(string username) => Owner is null || string.Equals(Owner, username, StringComparison.Ordinal);
}

/// <summary>
/// One line of a playlist. <see cref="Song"/> is null for a song the library does not hold, which
/// keeps the text its line had; <see cref="Key"/> is the song's id, else <c>missing:</c> and the line.
/// </summary>
public sealed record PlaylistLine(string Key, string Location, string? Title, string? Artist, int? Seconds, Song? Song);

/// <param name="Rules">Set for a smart playlist, whose lines are the songs the rules choose now.</param>
/// <param name="IsWritable">False for a file that is not UTF-8, which is never written.</param>
public sealed record PlaylistRecord(PlaylistSummary Summary, IReadOnlyList<PlaylistLine> Lines, SmartRules? Rules, bool IsWritable);

/// <summary>What a change makes of a playlist; what is null stays.</summary>
/// <param name="Keys">The whole song list by <see cref="PlaylistLine.Key"/>, in the new order: a key not in the playlist is a song to add, one left out is removed.</param>
public sealed record PlaylistChange
{
    public string? Name { get; init; }
    public string? Comment { get; init; }
    public bool? IsPublic { get; init; }
    public IReadOnlyList<string>? Keys { get; init; }
}

public enum PlaylistRefusal
{
    /// <summary>The server's setting says files are not to be changed.</summary>
    WritesOff,

    /// <summary>The music root looks unmounted.</summary>
    NotMounted,

    /// <summary>The file is not UTF-8, so it would be damaged by a write.</summary>
    NotWritable,

    /// <summary>The songs of a smart playlist are its rules' to choose.</summary>
    SmartPlaylist,

    /// <summary>No trash folder is set.</summary>
    NoTrash,

    /// <summary>The rules are not ones the library can run.</summary>
    BadRules,
}

public sealed class PlaylistRefusedException(PlaylistRefusal refusal, string reason) : Exception(reason)
{
    public PlaylistRefusal Refusal { get; } = refusal;
}

public sealed record SmartPreview(IReadOnlyList<Song> Songs, TimeSpan Duration);

/// <param name="Written">False for a dry run: file writes are off, and nothing was saved.</param>
/// <param name="Playlist">The saved playlist; null where it was a dry run of a new one.</param>
public sealed record SmartSaveResult(bool Written, SmartPreview Preview, PlaylistRecord? Playlist);
