namespace Fonoteca.Listening.Accounts;

/// <summary>
/// Keys an account makes for other programs. A key is shown once, when it is made; only its hash is
/// kept, so nothing can read one back.
/// </summary>
public interface IApiKeys
{
    /// <summary>The most keys one account may hold.</summary>
    const int MostPerAccount = 20;

    Task<IReadOnlyList<ApiKeyInfo>> ListAsync(Account account, CancellationToken cancellationToken);

    /// <summary>The new key's details and the key itself; null where the account holds the most already.</summary>
    Task<(ApiKeyInfo Info, string Key)?> CreateAsync(Account account, string name, CancellationToken cancellationToken);

    /// <summary>False where the account has no such key.</summary>
    Task<bool> RevokeAsync(Account account, string id, CancellationToken cancellationToken);
}

public sealed record ApiKeyInfo(string Id, string Name, DateTimeOffset Created, DateTimeOffset? LastUsed);
