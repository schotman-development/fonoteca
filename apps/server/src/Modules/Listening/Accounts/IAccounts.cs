namespace Fonoteca.Listening.Accounts;

/// <summary>
/// The accounts, administered. No two names differ only in case, and there is always an account
/// with <see cref="AccountRoles.Admin"/> once there has been one: a change that would break either
/// is refused whole.
/// </summary>
public interface IAccounts
{
    Task<IReadOnlyList<Account>> GetAllAsync(CancellationToken cancellationToken);

    Task<Account?> FindAsync(string username, CancellationToken cancellationToken);

    Task<AccountChange> AddAsync(Account account, string password, CancellationToken cancellationToken);

    /// <summary>Replaces the account of the same name; it never adds one.</summary>
    Task<AccountChange> SaveAsync(Account account, CancellationToken cancellationToken);

    /// <summary>
    /// Saves what <paramref name="change"/> makes of the account as it is when its turn comes, so that
    /// two changes to different fields both stay. Replaces nothing of another name.
    /// </summary>
    Task<AccountChange> ChangeAsync(string username, Func<Account, Account> change, CancellationToken cancellationToken);

    Task<AccountChange> SetPasswordAsync(string username, string password, CancellationToken cancellationToken);

    /// <summary>
    /// Removes the account and everything that is its own: hearts, ratings, plays and playlists. A
    /// later account of the same name starts with nothing.
    /// </summary>
    Task<AccountChange> DeleteAsync(string username, CancellationToken cancellationToken);
}

public enum AccountChange
{
    Done,
    NotFound,
    NameTaken,
    LastAdmin,
}
