using Fonoteca.Listening.Storage;
using Microsoft.EntityFrameworkCore;

namespace Fonoteca.Listening.Accounts;

internal sealed class SessionStore(IDbContextFactory<ListeningDbContext> database, TimeProvider time) : ISessions
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromDays(30);

    /// <summary>Use is written down no more often than this, so a page of requests is not a page of writes.</summary>
    private static readonly TimeSpan WriteUseAfter = TimeSpan.FromHours(1);

    public async Task<string> StartAsync(Account account, CancellationToken cancellationToken)
    {
        var token = Secrets.Make("");
        var now = time.GetUtcNow();
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

        // Nothing else removes them, and signing in is rare enough to carry the sweep.
        await context.Sessions.Where(row => row.Expires <= now).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        context.Sessions.Add(new SessionRow
        {
            TokenHash = Secrets.Hash(token),
            AccountId = account.Id,
            Created = now,
            LastUsed = now,
            Expires = now + Lifetime,
        });
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return token;
    }

    public async Task<Account?> FindAsync(string token, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        var hash = Secrets.Hash(token);
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var session = await context.Sessions.FirstOrDefaultAsync(row => row.TokenHash == hash, cancellationToken).ConfigureAwait(false);
        if (session is null || session.Expires <= now)
        {
            return null;
        }

        var account = await context.Accounts.AsNoTracking()
            .FirstOrDefaultAsync(row => row.Id == session.AccountId, cancellationToken)
            .ConfigureAwait(false);
        if (session.LastUsed + WriteUseAfter <= now)
        {
            session.LastUsed = now;
            session.Expires = now + Lifetime;
            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        return account is null ? null : AccountStore.AsAccount(account);
    }

    public async Task EndAsync(string token, CancellationToken cancellationToken)
    {
        var hash = Secrets.Hash(token);
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await context.Sessions.Where(row => row.TokenHash == hash).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task EndOthersAsync(Account account, string keepToken, CancellationToken cancellationToken)
    {
        var keep = Secrets.Hash(keepToken);
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await context.Sessions
            .Where(row => row.AccountId == account.Id && row.TokenHash != keep)
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);
    }
}
