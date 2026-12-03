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

    /// <summary>What every account is playing at the moment.</summary>
    Task<IReadOnlyList<PlayingNow>> GetPlayingNowAsync(CancellationToken cancellationToken);
}

/// <summary><see cref="PlayerId"/> tells apart the players listed together.</summary>
public sealed record PlayingNow(
    string Username,
    string SongId,
    DateTimeOffset Since,
    int PlayerId,
    string? PlayerName = null);
