namespace Fonoteca.Listening.Accounts;

/// <summary>
/// Sign-ins on the web API. A session is a random token, kept only as a hash, that lasts a month
/// from when it was last used. A new password ends every session of the account.
/// </summary>
public interface ISessions
{
    /// <summary>Starts a session for the account and returns its token, which is kept nowhere else.</summary>
    Task<string> StartAsync(Account account, CancellationToken cancellationToken);

    /// <summary>The account a token belongs to, as it is now; null where the token is unknown or has expired.</summary>
    Task<Account?> FindAsync(string token, CancellationToken cancellationToken);

    Task EndAsync(string token, CancellationToken cancellationToken);

    /// <summary>Ends every session of the account but this one.</summary>
    Task EndOthersAsync(Account account, string keepToken, CancellationToken cancellationToken);
}
