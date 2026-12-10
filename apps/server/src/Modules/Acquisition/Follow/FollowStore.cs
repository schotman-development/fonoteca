using Fonoteca.Acquisition.Storage;
using Microsoft.EntityFrameworkCore;

namespace Fonoteca.Acquisition.Follow;

internal sealed class FollowStore(IDbContextFactory<AcquisitionDbContext> database, TimeProvider time) : IFollows
{
    /// <summary>Each followed artist costs a search at every provider a day, so an account's list is bounded.</summary>
    public const int MaximumPerAccount = 500;

    public async Task<IReadOnlyList<Follow>> GetAsync(string accountId, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        return await context.Follows
            .Where(row => row.AccountId == accountId)
            .OrderBy(row => row.Key)
            .Select(row => new Follow(row.Name, row.At))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<FollowOutcome> AddAsync(string accountId, string name, CancellationToken cancellationToken)
    {
        if (!Names.IsUsable(name))
        {
            return FollowOutcome.BadName;
        }

        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        if (await context.Follows.CountAsync(row => row.AccountId == accountId, cancellationToken).ConfigureAwait(false) >= MaximumPerAccount)
        {
            return FollowOutcome.TooMany;
        }

        name = name.Trim();
        var key = Names.Fold(name);
        var now = time.GetUtcNow();
        var added = await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO acquisition.follows ("AccountId", "Key", "Name", "At")
            VALUES ({accountId}, {key}, {name}, {now})
            ON CONFLICT DO NOTHING
            """,
            cancellationToken).ConfigureAwait(false);
        return added == 1 ? FollowOutcome.Added : FollowOutcome.AlreadyFollowed;
    }

    public async Task<bool> RemoveAsync(string accountId, string name, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var key = Names.Fold(name);
        return await context.Follows
            .Where(row => row.AccountId == accountId && row.Key == key)
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false) == 1;
    }
}
