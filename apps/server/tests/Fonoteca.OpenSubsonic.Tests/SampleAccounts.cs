using System.Security.Cryptography;
using System.Text;
using Fonoteca.Listening.Accounts;

namespace Fonoteca.OpenSubsonic.Tests;

/// <summary>
/// <c>joe</c> and <c>ann</c> with every role but admin, and the admin <c>boss</c>, all with one
/// password until one is changed. Writes change the list, with no rule of their own beyond what a
/// test sets <see cref="Refusal"/> to.
/// </summary>
internal sealed class SampleAccounts : IAccountAuthentication, IAccounts
{
    public const AccountRoles Everyday = AccountRoles.Settings | AccountRoles.Stream | AccountRoles.Download
        | AccountRoles.Upload | AccountRoles.CoverArt | AccountRoles.Comment;

    private readonly object writes = new();

    public List<Account> All { get; } =
    [
        new(SurfaceUnderTest.Username) { Roles = Everyday },
        new(SurfaceUnderTest.Other) { Roles = Everyday },
        new(SurfaceUnderTest.Admin) { Roles = Everyday | AccountRoles.Admin },
    ];

    /// <summary>The passwords set since the start, by username.</summary>
    public Dictionary<string, string> Passwords { get; } = [];

    /// <summary>What every write answers instead of writing, where set.</summary>
    public AccountChange? Refusal { get; init; }

    /// <summary>Replaces what an account may do and see.</summary>
    public SampleAccounts With(string username, Func<Account, Account> change)
    {
        var place = All.FindIndex(account => account.Username == username);
        All[place] = change(All[place]);
        return this;
    }

    public Task<Account?> FindByApiKeyAsync(string apiKey, CancellationToken cancellationToken) =>
        Answer(SurfaceUnderTest.Username, apiKey == SurfaceUnderTest.ApiKey);

    public Task<Account?> VerifyPasswordAsync(string username, string password, CancellationToken token) =>
        Answer(username, password == PasswordOf(username));

    public Task<Account?> VerifyTokenAsync(string username, string token, string salt, CancellationToken stop)
    {
#pragma warning disable CA5351 // The protocol defines the token as an MD5.
        var expected = Convert.ToHexStringLower(MD5.HashData(Encoding.UTF8.GetBytes(PasswordOf(username) + salt)));
#pragma warning restore CA5351
        return Answer(username, token == expected);
    }

    public Task<IReadOnlyList<Account>> GetAllAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Account>>(All.ToList());

    public Task<Account?> FindAsync(string username, CancellationToken cancellationToken) =>
        Task.FromResult(Find(username));

    public Task<AccountChange> AddAsync(Account account, string password, CancellationToken cancellationToken) =>
        Write(() =>
        {
            All.Add(account);
            Passwords[account.Username] = password;
        });

    public Task<AccountChange> SaveAsync(Account account, CancellationToken cancellationToken) =>
        Write(() => With(account.Username, _ => account), account.Username);

    public Task<AccountChange> ChangeAsync(string username, Func<Account, Account> change, CancellationToken cancellationToken) =>
        Write(() => With(username, change), username);

    public Task<AccountChange> SetPasswordAsync(string username, string password, CancellationToken stop) =>
        Write(() => Passwords[username] = password, username);

    public Task<AccountChange> DeleteAsync(string username, CancellationToken cancellationToken) =>
        Write(() => All.RemoveAll(account => account.Username == username), username);

    // One write at a time, as the real accounts hold a row lock, so that two requests at once cannot undo each other.
    private Task<AccountChange> Write(Action write, string? existing = null)
    {
        lock (writes)
        {
            var refusal = Refusal ?? (existing is not null && Find(existing) is null ? AccountChange.NotFound : null);
            if (refusal is null)
            {
                write();
            }

            return Task.FromResult(refusal ?? AccountChange.Done);
        }
    }

    private Account? Find(string username) => All.Find(account => account.Username == username);

    private string PasswordOf(string username) =>
        Passwords.GetValueOrDefault(username, SurfaceUnderTest.Password);

    private Task<Account?> Answer(string username, bool isSecretRight) =>
        Task.FromResult(isSecretRight ? Find(username) : null);
}
