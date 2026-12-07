using Fonoteca.Listening.Storage;
using Microsoft.EntityFrameworkCore;

namespace Fonoteca.Listening.Accounts;

internal sealed class ApiKeyStore(IDbContextFactory<ListeningDbContext> database, TimeProvider time) : IApiKeys
{
    public const string Prefix = "fk_";

    public async Task<IReadOnlyList<ApiKeyInfo>> ListAsync(Account account, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        return (await context.ApiKeys.AsNoTracking()
                .Where(row => row.AccountId == account.Id)
                .OrderBy(row => row.Created)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false))
            .Select(row => new ApiKeyInfo(row.Id, row.Name, row.Created, row.LastUsed))
            .ToList();
    }

    public async Task<(ApiKeyInfo Info, string Key)?> CreateAsync(Account account, string name, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        if (await context.ApiKeys.CountAsync(row => row.AccountId == account.Id, cancellationToken).ConfigureAwait(false)
            >= IApiKeys.MostPerAccount)
        {
            return null;
        }

        var key = Secrets.Make(Prefix);
        var row = new ApiKeyRow
        {
            Id = Guid.CreateVersion7().ToString("n"),
            AccountId = account.Id,
            Name = name,
            KeyHash = Secrets.Hash(key),
            Created = time.GetUtcNow(),
        };
        context.ApiKeys.Add(row);
        await AccountGone.IgnoreAsync(() => context.SaveChangesAsync(cancellationToken)).ConfigureAwait(false);
        return (new ApiKeyInfo(row.Id, row.Name, row.Created, null), key);
    }

    public async Task<bool> RevokeAsync(Account account, string id, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        return await context.ApiKeys
            .Where(row => row.AccountId == account.Id && row.Id == id)
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false) > 0;
    }
}
