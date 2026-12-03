using Fonoteca.Listening.Accounts;

namespace Fonoteca.Listening.Hearts;

public interface IRatings
{
    /// <summary>The ids of what the account has rated, highest first.</summary>
    Task<IReadOnlyList<string>> GetHighestRatedAsync(Account account, CancellationToken cancellationToken);

    /// <summary>The account's rating of everything it has rated, from 1 to 5, by id.</summary>
    Task<IReadOnlyDictionary<string, int>> GetRatingsAsync(Account account, CancellationToken cancellationToken);

    /// <summary>Rates each id from 1 to 5, or removes its rating with 0.</summary>
    Task SetAsync(Account account, IReadOnlyList<string> ids, int rating, CancellationToken cancellationToken);
}
