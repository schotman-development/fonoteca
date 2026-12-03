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

    /// <summary>What every account is playing at the moment.</summary>
    Task<IReadOnlyList<PlayingNow>> GetPlayingNowAsync(CancellationToken cancellationToken);
}

/// <summary>The album comes with the play, as this module cannot ask the library for it.</summary>
public sealed record Play(string SongId, string? AlbumId, DateTimeOffset At);

public sealed record PlayTally(long Count, DateTimeOffset LastAt);

/// <summary><see cref="PlayerId"/> tells apart the players listed together.</summary>
public sealed record PlayingNow(
    string Username,
    string SongId,
    DateTimeOffset Since,
    int PlayerId,
    string? PlayerName = null);
