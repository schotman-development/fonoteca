using System.Security.Cryptography;
using System.Text;
using Fonoteca.Listening.Accounts;

namespace Fonoteca.Host;

/// <summary>
/// Accounts kept until the host stops, so a client can be tried before the Listening module has
/// any. It starts with one admin whose secrets are new at every start, printed once and stored
/// nowhere. Goes when the module arrives.
/// </summary>
internal sealed class StandInAccounts(StandInListening listening, StandInPlaylists playlists)
    : IAccountAuthentication, IAccounts, IAvatars
{
    private const string FirstUsername = "dev";

    private readonly Lock _writing = new();
    // Keyed by the name with its case folded, so that no two names differ only in it.
    private readonly Dictionary<string, (Account Account, string Password)> _users = new(StringComparer.Ordinal);

    private string? _apiKey;

    public void CreateFirstAccount()
    {
        var password = RandomSecret();
        var everyRole = Enum.GetValues<AccountRoles>().Aggregate((roles, role) => roles | role);
        var first = new Account(FirstUsername) { Id = NewId(), Roles = everyRole };
        _users[Fold(FirstUsername)] = (first, password);
        _apiKey = RandomSecret();
        Console.WriteLine($"Stand-in account: user {FirstUsername}, password {password}, API key {_apiKey}");
    }

    Task<Avatar?> IAvatars.FindAsync(string username, CancellationToken cancellationToken) =>
        Task.FromResult<Avatar?>(null);

    public Task<Account?> FindByApiKeyAsync(string apiKey, CancellationToken cancellationToken)
    {
        lock (_writing)
        {
            return Task.FromResult(_apiKey is { } key && Matches(apiKey, key) ? Find(FirstUsername)?.Account : null);
        }
    }

    public Task<Account?> VerifyPasswordAsync(string username, string password, CancellationToken cancellationToken)
    {
        lock (_writing)
        {
            var user = Find(username);
            return Task.FromResult(user is { } found && Matches(password, found.Password) ? found.Account : null);
        }
    }

    public Task<Account?> VerifyTokenAsync(
        string username,
        string token,
        string salt,
        CancellationToken cancellationToken)
    {
        lock (_writing)
        {
            if (Find(username) is not { } user)
            {
                return Task.FromResult<Account?>(null);
            }

#pragma warning disable CA5351 // The protocol defines the token as an MD5.
            var expected = Convert.ToHexStringLower(MD5.HashData(Encoding.UTF8.GetBytes(user.Password + salt)));
#pragma warning restore CA5351
            return Task.FromResult(Matches(token, expected) ? user.Account : null);
        }
    }

    public Task<IReadOnlyList<Account>> GetAllAsync(CancellationToken cancellationToken)
    {
        lock (_writing)
        {
            return Task.FromResult<IReadOnlyList<Account>>(_users.Values
                .Select(user => user.Account)
                .OrderBy(account => account.Username, StringComparer.CurrentCultureIgnoreCase)
                .ToList());
        }
    }

    public Task<Account?> FindAsync(string username, CancellationToken cancellationToken)
    {
        lock (_writing)
        {
            return Task.FromResult(Find(username)?.Account);
        }
    }

    public Task<AccountChange> AddAsync(Account account, string password, CancellationToken cancellationToken)
    {
        lock (_writing)
        {
            return Task.FromResult(_users.TryAdd(Fold(account.Username), (account with { Id = NewId() }, password))
                ? AccountChange.Done
                : AccountChange.NameTaken);
        }
    }

    public Task<AccountChange> SaveAsync(Account account, CancellationToken cancellationToken)
    {
        lock (_writing)
        {
            if (Find(account.Username) is not { } user)
            {
                return Task.FromResult(AccountChange.NotFound);
            }

            if (!account.IsAdmin && IsLastAdmin(user.Account))
            {
                return Task.FromResult(AccountChange.LastAdmin);
            }

            _users[Fold(account.Username)] = (account with { Id = user.Account.Id }, user.Password);
            return Task.FromResult(AccountChange.Done);
        }
    }

    public Task<AccountChange> SetPasswordAsync(
        string username,
        string password,
        CancellationToken cancellationToken)
    {
        lock (_writing)
        {
            if (Find(username) is not { } user)
            {
                return Task.FromResult(AccountChange.NotFound);
            }

            _users[Fold(username)] = (user.Account, password);
            return Task.FromResult(AccountChange.Done);
        }
    }

    public Task<AccountChange> DeleteAsync(string username, CancellationToken cancellationToken)
    {
        lock (_writing)
        {
            if (Find(username) is not { } user)
            {
                return Task.FromResult(AccountChange.NotFound);
            }

            if (IsLastAdmin(user.Account))
            {
                return Task.FromResult(AccountChange.LastAdmin);
            }

            _users.Remove(Fold(username));
            if (username == FirstUsername)
            {
                _apiKey = null;
            }

            listening.Forget(username);
            playlists.Forget(username);
            return Task.FromResult(AccountChange.Done);
        }
    }

    private (Account Account, string Password)? Find(string username) =>
        _users.TryGetValue(Fold(username), out var user) && user.Account.Username == username ? user : null;

    // Up and then down: either alone leaves apart letters such as the Kelvin sign and k.
    private static string Fold(string username) => username.ToUpperInvariant().ToLowerInvariant();

    private static string NewId() => Guid.CreateVersion7().ToString("n");

    private bool IsLastAdmin(Account account) =>
        account.IsAdmin && _users.Values.Count(user => user.Account.IsAdmin) == 1;

    private static string RandomSecret() => RandomNumberGenerator.GetHexString(24, lowercase: true);

    private static bool Matches(string given, string expected) =>
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(given), Encoding.UTF8.GetBytes(expected));
}
