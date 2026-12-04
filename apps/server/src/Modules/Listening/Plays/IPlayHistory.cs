using Fonoteca.Listening.Accounts;

namespace Fonoteca.Listening.Plays;

public interface IPlayHistory
{
    /// <summary>The ids of the albums the account has played, most plays first.</summary>
    Task<IReadOnlyList<string>> GetMostPlayedAlbumsAsync(Account account, CancellationToken cancellationToken);

    /// <summary>The ids of the albums the account has played, last played first.</summary>
    Task<IReadOnlyList<string>> GetRecentlyPlayedAlbumsAsync(
        Account account,
        CancellationToken cancellationToken);

    /// <summary>
    /// How often and when last the account played each song and album it has played, by id.
    /// </summary>
    Task<IReadOnlyDictionary<string, PlayTally>> GetTalliesAsync(
        Account account,
        CancellationToken cancellationToken);

    Task RecordAsync(Account account, IReadOnlyList<Play> plays, CancellationToken cancellationToken);

    /// <summary>
    /// Notes that the account has started a song on a player. It replaces what that player was
    /// playing and is listed until <see cref="NowPlayingSpan"/> has passed.
    /// </summary>
    Task StartPlayingAsync(
        Account account,
        string songId,
        TimeSpan? songLength,
        string playerName,
        CancellationToken cancellationToken);

    /// <summary>
    /// Takes in where a player says it is. Any report but a stop replaces what that player was
    /// playing, listed as <see cref="PlaybackRules"/> has it. A stop counts only against the same
    /// song still listed for that player: it ends it, and records a play where
    /// <see cref="PlaybackRules.IsPlay"/> says so and the report does not ask otherwise.
    /// </summary>
    Task ReportPlaybackAsync(Account account, PlaybackReport report, CancellationToken cancellationToken);

    /// <summary>What every account is playing at the moment.</summary>
    Task<IReadOnlyList<PlayingNow>> GetPlayingNowAsync(CancellationToken cancellationToken);
}

/// <summary>The album comes with the play, as this module cannot ask the library for it.</summary>
public sealed record Play(string SongId, string? AlbumId, DateTimeOffset At);

public sealed record PlayTally(long Count, DateTimeOffset LastAt);

/// <summary>
/// <see cref="PlayerId"/> tells apart the players listed together. <see cref="Since"/> is when the
/// player was last heard from, and <see cref="Timeline"/> is there where it reports its position.
/// </summary>
public sealed record PlayingNow(
    string Username,
    string SongId,
    DateTimeOffset Since,
    int PlayerId,
    string? PlayerName = null,
    PlaybackTimeline? Timeline = null);

public enum PlaybackState
{
    Starting,
    Playing,
    Paused,
    Stopped,
}

/// <summary>Where a song is, and how many times its normal speed it is played at.</summary>
public sealed record PlaybackTimeline(PlaybackState State, TimeSpan Position, double Rate);

public sealed record PlaybackReport(
    string SongId,
    string? AlbumId,
    TimeSpan? SongLength,
    string PlayerName,
    PlaybackTimeline Timeline,
    bool IsScrobbleIgnored);
