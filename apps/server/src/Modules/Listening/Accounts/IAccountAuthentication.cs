namespace Fonoteca.Listening.Accounts;

public sealed record Account(string Username, bool IsAdmin = false);

/// <summary>
/// Answers whose credentials these are, or null where they are nobody's. The check happens
/// behind this interface so that no caller ever holds a stored password.
/// </summary>
public interface IAccountAuthentication
{
    Task<Account?> FindByApiKeyAsync(string apiKey, CancellationToken cancellationToken);

    Task<Account?> VerifyPasswordAsync(string username, string password, CancellationToken cancellationToken);

    /// <summary><paramref name="token"/> is the lower-case hex MD5 of the password followed by <paramref name="salt"/>.</summary>
    Task<Account?> VerifyTokenAsync(string username, string token, string salt, CancellationToken cancellationToken);
}
