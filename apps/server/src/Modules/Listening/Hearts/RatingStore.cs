using Fonoteca.Listening.Accounts;
using Fonoteca.Listening.Storage;
using Microsoft.EntityFrameworkCore;

namespace Fonoteca.Listening.Hearts;

internal sealed class RatingStore(IDbContextFactory<ListeningDbContext> database) : IRatings
{
    public async Task<IReadOnlyList<string>> GetHighestRatedAsync(Account account, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        return await context.Ratings
            .Where(rating => rating.AccountId == account.Id)
            .OrderByDescending(rating => rating.Value)
            .ThenBy(rating => rating.ItemId)
            .Select(rating => rating.ItemId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyDictionary<string, int>> GetRatingsAsync(
        Account account,
        CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        return await context.Ratings
            .Where(rating => rating.AccountId == account.Id)
            .ToDictionaryAsync(rating => rating.ItemId, rating => rating.Value, cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task SetAsync(Account account, IReadOnlyList<string> ids, int rating, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var rated = ids.ToArray();
        if (rating == 0)
        {
            rated = rated.Where(id => !Nul.In(id)).ToArray();
            await context.Ratings
                .Where(row => row.AccountId == account.Id && rated.Contains(row.ItemId))
                .ExecuteDeleteAsync(cancellationToken)
                .ConfigureAwait(false);
            return;
        }

        await AccountGone.IgnoreAsync(() => context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO listening.ratings ("AccountId", "ItemId", "Value")
            SELECT {account.Id}, id, {rating} FROM unnest({rated}) AS id
            ON CONFLICT ("AccountId", "ItemId") DO UPDATE SET "Value" = EXCLUDED."Value"
            """,
            cancellationToken)).ConfigureAwait(false);
    }
}
