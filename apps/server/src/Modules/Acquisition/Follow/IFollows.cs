namespace Fonoteca.Acquisition.Follow;

/// <summary>The artists each account follows, by name: an artist may be followed before the library holds a song of theirs.</summary>
public interface IFollows
{
    /// <summary>By name.</summary>
    Task<IReadOnlyList<Follow>> GetAsync(string accountId, CancellationToken cancellationToken);

    Task<FollowOutcome> AddAsync(string accountId, string name, CancellationToken cancellationToken);

    /// <summary>False where the account did not follow the artist. Names alike but for case and accents are one artist.</summary>
    Task<bool> RemoveAsync(string accountId, string name, CancellationToken cancellationToken);
}

public sealed record Follow(string Name, DateTimeOffset At);

public enum FollowOutcome
{
    Added,
    AlreadyFollowed,
    BadName,
    TooMany,
}
