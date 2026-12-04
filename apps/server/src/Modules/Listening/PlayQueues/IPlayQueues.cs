using Fonoteca.Listening.Accounts;

namespace Fonoteca.Listening.PlayQueues;

/// <summary>
/// One play queue per account, kept as given, so a listener can go on in another player. Songs are
/// not checked: <see cref="PlayQueueRules.ShownBy"/> leaves out those that cannot be shown.
/// </summary>
public interface IPlayQueues
{
    /// <summary>Null where the account never saved one.</summary>
    Task<PlayQueueSave?> FindAsync(Account account, CancellationToken cancellationToken);

    /// <summary>Replaces the account's queue and stamps <see cref="PlayQueueSave.Changed"/>.</summary>
    Task SaveAsync(Account account, PlayQueueState queue, string changedBy, CancellationToken cancellationToken);
}

/// <summary>
/// The current song is told by its place, since a song may be queued twice; it is null only where
/// there are no songs. The position is within it.
/// </summary>
public sealed record PlayQueueState(
    IReadOnlyList<string> SongIds,
    int? CurrentIndex,
    long PositionMilliseconds)
{
    public string? CurrentSongId => CurrentIndex is { } index ? SongIds[index] : null;
}

public sealed record PlayQueueSave(PlayQueueState State, string ChangedBy, DateTimeOffset Changed);
