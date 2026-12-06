using Fonoteca.Listening.Accounts;
using Fonoteca.Listening.Storage;
using Microsoft.EntityFrameworkCore;

namespace Fonoteca.Listening.Hearts;

internal sealed class HeartStore(IDbContextFactory<ListeningDbContext> database, TimeProvider time) : IHearts
{
    public async Task<IReadOnlyList<Heart>> GetHeartedAsync(Account account, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        return await context.Hearts
            .Where(heart => heart.AccountId == account.Id)
            .OrderByDescending(heart => heart.At)
            .ThenBy(heart => heart.ItemId)
            .Select(heart => new Heart(heart.ItemId, heart.At))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task AddAsync(Account account, IReadOnlyList<string> ids, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var now = time.GetUtcNow();
        await AccountGone.IgnoreAsync(() => context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO listening.hearts ("AccountId", "ItemId", "At")
            SELECT {account.Id}, id, {now} FROM unnest({ids.ToArray()}) AS id
            ON CONFLICT DO NOTHING
            """,
            cancellationToken)).ConfigureAwait(false);
    }

    public async Task RemoveAsync(Account account, IReadOnlyList<string> ids, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var removed = ids.Where(id => !Nul.In(id)).ToArray();
        await context.Hearts
            .Where(heart => heart.AccountId == account.Id && removed.Contains(heart.ItemId))
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);
    }
}
