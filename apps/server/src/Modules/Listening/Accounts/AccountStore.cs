using System.Security.Cryptography;
using System.Text;
using Fonoteca.Listening.Plays;
using Fonoteca.Listening.Storage;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Fonoteca.Listening.Accounts;

/// <summary>
/// The accounts. Changes that count the admins or the names run one at a time, under a lock the
/// database holds, so that two servers cannot both remove the last one.
/// </summary>
internal sealed class AccountStore(
    IDbContextFactory<ListeningDbContext> database,
    PasswordVault vault,
    PlayingBoard playing,
    TimeProvider time) : IAccountAuthentication, IAccounts
{
    private const long ChangeLock = 0x4C697374; // "List"

    private static readonly TimeSpan WriteUseAfter = TimeSpan.FromMinutes(1);

    public async Task<Account?> FindByApiKeyAsync(string apiKey, CancellationToken cancellationToken)
    {
        if (!apiKey.StartsWith(ApiKeyStore.Prefix, StringComparison.Ordinal))
        {
            return null;
        }

        var hash = Secrets.Hash(apiKey);
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var key = await context.ApiKeys.FirstOrDefaultAsync(row => row.KeyHash == hash, cancellationToken).ConfigureAwait(false);
        if (key is null)
        {
            return null;
        }

        // Written at most once a minute: a player asks for every song and cover with its key.
        var now = time.GetUtcNow();
        if (key.LastUsed is not { } last || last + WriteUseAfter <= now)
        {
            key.LastUsed = now;
            await AccountGone.IgnoreAsync(() => context.SaveChangesAsync(cancellationToken)).ConfigureAwait(false);
        }

        var row = await context.Accounts.AsNoTracking()
            .FirstOrDefaultAsync(account => account.Id == key.AccountId, cancellationToken)
            .ConfigureAwait(false);
        return row is null ? null : AsAccount(row);
    }

    /// <summary>Throws where the key does not open the passwords that were stored.</summary>
    public async Task RequireKeyAsync(CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var row = await context.Accounts.AsNoTracking().FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            _ = row is null ? null : vault.Open(row.Id, row.Password);
        }
        catch (CryptographicException exception)
        {
            throw new InvalidOperationException(
                "The password key does not open the stored passwords. It is not the key they were sealed with.",
                exception);
        }
    }

    public async Task<Account?> VerifyPasswordAsync(string username, string password, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var row = await FindRowAsync(context, username, cancellationToken).ConfigureAwait(false);
        return row is not null && Matches(password, vault.Open(row.Id, row.Password)) ? AsAccount(row) : null;
    }

    public async Task<Account?> VerifyTokenAsync(
        string username,
        string token,
        string salt,
        CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        if (await FindRowAsync(context, username, cancellationToken).ConfigureAwait(false) is not { } row)
        {
            return null;
        }

#pragma warning disable CA5351 // The protocol defines the token as an MD5.
        var expected = Convert.ToHexStringLower(MD5.HashData(Encoding.UTF8.GetBytes(vault.Open(row.Id, row.Password) + salt)));
#pragma warning restore CA5351
        return Matches(token, expected) ? AsAccount(row) : null;
    }

    public async Task<IReadOnlyList<Account>> GetAllAsync(CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var rows = await context.Accounts.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows
            .OrderBy(row => row.Username, StringComparer.CurrentCultureIgnoreCase)
            .Select(AsAccount)
            .ToList();
    }

    public async Task<Account?> FindAsync(string username, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        return await FindRowAsync(context, username, cancellationToken).ConfigureAwait(false) is { } row
            ? AsAccount(row)
            : null;
    }

    public async Task<AccountChange> AddAsync(Account account, string password, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var id = Guid.CreateVersion7().ToString("n");
        var row = new AccountRow
        {
            Id = id,
            Username = account.Username,
            FoldedName = Fold(account.Username),
            Password = vault.Seal(id, password),
        };
        Copy(account, row);
        context.Accounts.Add(row);
        try
        {
            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return AccountChange.Done;
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return AccountChange.NameTaken;
        }
    }

    public Task<AccountChange> SaveAsync(Account account, CancellationToken cancellationToken) =>
        ChangeAsync(account.Username, _ => account, cancellationToken);

    public async Task<AccountChange> ChangeAsync(
        string username,
        Func<Account, Account> change,
        CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        using var transaction = await BeginChangeAsync(context, cancellationToken).ConfigureAwait(false);
        if (await FindRowAsync(context, username, cancellationToken).ConfigureAwait(false) is not { } row)
        {
            return AccountChange.NotFound;
        }

        var changed = change(AsAccount(row));
        if (!changed.IsAdmin && await IsLastAdminAsync(context, row, cancellationToken).ConfigureAwait(false))
        {
            return AccountChange.LastAdmin;
        }

        Copy(changed, row);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return AccountChange.Done;
    }

    public async Task<AccountChange> SetPasswordAsync(
        string username,
        string password,
        CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        if (await FindRowAsync(context, username, cancellationToken).ConfigureAwait(false) is not { } row)
        {
            return AccountChange.NotFound;
        }

        row.Password = vault.Seal(row.Id, password);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        // Whoever held a session under the old password no longer does.
        await context.Sessions.Where(session => session.AccountId == row.Id).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        return AccountChange.Done;
    }

    public async Task<AccountChange> DeleteAsync(string username, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        using var transaction = await BeginChangeAsync(context, cancellationToken).ConfigureAwait(false);
        if (await FindRowAsync(context, username, cancellationToken).ConfigureAwait(false) is not { } row)
        {
            return AccountChange.NotFound;
        }

        if (await IsLastAdminAsync(context, row, cancellationToken).ConfigureAwait(false))
        {
            return AccountChange.LastAdmin;
        }

        // The database takes the hearts, ratings, plays, playlists and queue with it.
        context.Accounts.Remove(row);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        playing.Forget(username);
        return AccountChange.Done;
    }

    private static async Task<Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction> BeginChangeAsync(
        ListeningDbContext context,
        CancellationToken cancellationToken)
    {
        var transaction = await context.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await context.Database
            .ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({ChangeLock})", cancellationToken)
            .ConfigureAwait(false);
        return transaction;
    }

    // A name is found only as it was written, though no two differ only in case.
    internal static async Task<AccountRow?> FindRowAsync(
        ListeningDbContext context,
        string username,
        CancellationToken cancellationToken)
    {
        if (Nul.In(username))
        {
            return null;
        }

        var folded = Fold(username);
        var row = await context.Accounts
            .SingleOrDefaultAsync(account => account.FoldedName == folded, cancellationToken)
            .ConfigureAwait(false);
        return row?.Username == username ? row : null;
    }

    private static async Task<bool> IsLastAdminAsync(
        ListeningDbContext context,
        AccountRow row,
        CancellationToken cancellationToken) =>
        IsAdmin(row)
        && await context.Accounts
            .CountAsync(account => (account.Roles & (int)AccountRoles.Admin) != 0, cancellationToken)
            .ConfigureAwait(false) == 1;

    private static bool IsAdmin(AccountRow row) => (row.Roles & (int)AccountRoles.Admin) != 0;

    private static void Copy(Account account, AccountRow row)
    {
        row.Roles = (int)account.Roles;
        row.Email = account.Email;
        row.DisplayName = account.DisplayName;
        row.MaximumBitRateKbps = account.MaximumBitRateKbps;
        row.MusicRootIds = account.MusicRootIds?.ToArray();
    }

    internal static Account AsAccount(AccountRow row) =>
        new(row.Username)
        {
            Id = row.Id,
            Roles = (AccountRoles)row.Roles,
            Email = row.Email,
            DisplayName = row.DisplayName,
            MaximumBitRateKbps = row.MaximumBitRateKbps,
            MusicRootIds = row.MusicRootIds,
        };

    // Up and then down: either alone leaves apart letters such as the Kelvin sign and k.
    private static string Fold(string username) => username.ToUpperInvariant().ToLowerInvariant();

    private static bool Matches(string given, string expected) =>
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(given), Encoding.UTF8.GetBytes(expected));
}
