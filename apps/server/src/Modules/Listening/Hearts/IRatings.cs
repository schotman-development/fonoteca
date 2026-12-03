using Fonoteca.Listening.Accounts;

namespace Fonoteca.Listening.Hearts;

public interface IRatings
{
    /// <summary>The ids of what the account has rated, highest first.</summary>
    Task<IReadOnlyList<string>> GetHighestRatedAsync(Account account, CancellationToken cancellationToken);
}
