using Fonoteca.Listening.Accounts;

namespace Fonoteca.Listening.Hearts;

public interface IHearts
{
    /// <summary>Everything the account has hearted, newest first, each id once.</summary>
    Task<IReadOnlyList<Heart>> GetHeartedAsync(Account account, CancellationToken cancellationToken);
}

/// <summary><see cref="Id"/> is a song's, an album's, an artist's or a folder's.</summary>
public sealed record Heart(string Id, DateTimeOffset At);
