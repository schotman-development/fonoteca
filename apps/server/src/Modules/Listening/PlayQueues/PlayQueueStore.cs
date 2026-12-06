using Fonoteca.Listening.Accounts;
using Fonoteca.Listening.Storage;
using Microsoft.EntityFrameworkCore;

namespace Fonoteca.Listening.PlayQueues;

internal sealed class PlayQueueStore(IDbContextFactory<ListeningDbContext> database, TimeProvider time) : IPlayQueues
{
    public async Task<PlayQueueSave?> FindAsync(Account account, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var row = await context.PlayQueues
            .AsNoTracking()
            .SingleOrDefaultAsync(queue => queue.AccountId == account.Id, cancellationToken)
            .ConfigureAwait(false);
        return row is null
            ? null
            : new PlayQueueSave(
                new PlayQueueState(row.SongIds, row.CurrentIndex, row.PositionMilliseconds),
                row.ChangedBy,
                row.Changed);
    }

    public async Task SaveAsync(
        Account account,
        PlayQueueState queue,
        string changedBy,
        CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var songIds = queue.SongIds.ToArray();
        await AccountGone.IgnoreAsync(() => context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO listening.play_queues ("AccountId", "SongIds", "CurrentIndex", "PositionMilliseconds", "ChangedBy", "Changed")
            VALUES ({account.Id}, {songIds}, {queue.CurrentIndex}, {queue.PositionMilliseconds}, {changedBy}, {time.GetUtcNow()})
            ON CONFLICT ("AccountId") DO UPDATE SET
                "SongIds" = EXCLUDED."SongIds",
                "CurrentIndex" = EXCLUDED."CurrentIndex",
                "PositionMilliseconds" = EXCLUDED."PositionMilliseconds",
                "ChangedBy" = EXCLUDED."ChangedBy",
                "Changed" = EXCLUDED."Changed"
            """,
            cancellationToken)).ConfigureAwait(false);
    }
}
