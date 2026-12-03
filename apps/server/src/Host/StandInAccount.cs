using System.Security.Cryptography;
using System.Text;
using Fonoteca.Listening.Accounts;

namespace Fonoteca.Host;

/// <summary>
/// One account so a client can be tried before the Listening module has accounts. Its secrets are
/// new at every start, printed once and stored nowhere. Goes when the module arrives.
/// </summary>
internal sealed class StandInAccount : IAccountAuthentication, IAvatars
{
    private const string Username = "dev";

    private static readonly Account Account = new(Username, IsAdmin: true);

    private readonly string _password = RandomSecret();
    private readonly string _apiKey = RandomSecret();

    public static StandInAccount Create() => new();

    Task<Avatar?> IAvatars.FindAsync(string username, CancellationToken cancellationToken) =>
        Task.FromResult<Avatar?>(null);

    public void Announce() =>
        Console.WriteLine($"Stand-in account: user {Username}, password {_password}, API key {_apiKey}");

    public Task<Account?> FindByApiKeyAsync(string apiKey, CancellationToken cancellationToken) =>
        Answer(Matches(apiKey, _apiKey));

    public Task<Account?> VerifyPasswordAsync(string username, string password, CancellationToken cancellationToken) =>
        Answer(username == Username && Matches(password, _password));

    public Task<Account?> VerifyTokenAsync(
        string username,
        string token,
        string salt,
        CancellationToken cancellationToken)
    {
#pragma warning disable CA5351 // The protocol defines the token as an MD5.
        var expected = Convert.ToHexStringLower(MD5.HashData(Encoding.UTF8.GetBytes(_password + salt)));
#pragma warning restore CA5351
        return Answer(username == Username && Matches(token, expected));
    }

    private static string RandomSecret() => RandomNumberGenerator.GetHexString(24, lowercase: true);

    private static bool Matches(string given, string expected) =>
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(given), Encoding.UTF8.GetBytes(expected));

    private static Task<Account?> Answer(bool isRight) => Task.FromResult(isRight ? Account : null);
}
