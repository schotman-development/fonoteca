using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Fonoteca.Listening.Accounts;
using Fonoteca.OpenSubsonic.Protocol;
using Microsoft.Extensions.DependencyInjection;

namespace Fonoteca.OpenSubsonic.Retrieval;

/// <summary>
/// Links a player follows without signing in, as it does the ones in an HLS playlist. A link names
/// one thing, expires, and carries no credential. The key is new with each start.
/// </summary>
internal sealed class SignedLinks(TimeProvider time)
{
    private const string ExpiryName = "expires";
    private const string SignatureName = "signature";

    private static readonly TimeSpan Lifetime = TimeSpan.FromHours(12);

    private readonly byte[] _key = RandomNumberGenerator.GetBytes(32);

    /// <summary>A link relative to <c>/rest/</c> that holds these values and nothing else.</summary>
    public string To(string method, params (string Name, string Value)[] values) =>
        To(method, notAfter: null, values);

    /// <summary>As above, but never good for longer than <paramref name="notAfter"/>, where given.</summary>
    public string To(string method, DateTimeOffset? notAfter, params (string Name, string Value)[] values)
    {
        var expiry = time.GetUtcNow() + Lifetime;
        var expires = (notAfter < expiry ? notAfter.Value : expiry).ToUnixTimeSeconds()
            .ToString(CultureInfo.InvariantCulture);
        (string Name, string Value)[] signed = [.. values, (ExpiryName, expires)];
        var query = string.Join('&', signed.Append((SignatureName, Sign(method, signed)))
            .Select(value => $"{value.Item1}={Uri.EscapeDataString(value.Item2)}"));
        return $"{method}?{query}";
    }

    /// <summary>The values of a link followed, refused unless it is one made here and still good.</summary>
    public IReadOnlyList<string> Read(string method, SubsonicParameters parameters, params string[] names) =>
        Read(method, parameters, out _, names);

    /// <summary>As above, saying also when the link stops being good.</summary>
    public IReadOnlyList<string> Read(
        string method,
        SubsonicParameters parameters,
        out DateTimeOffset expires,
        params string[] names)
    {
        (string Name, string Value)[] signed =
            [.. names.Append(ExpiryName).Select(name => (name, parameters.Find(name) ?? string.Empty))];
        var given = Encoding.UTF8.GetBytes(parameters.Find(SignatureName) ?? string.Empty);
        if (!CryptographicOperations.FixedTimeEquals(given, Encoding.UTF8.GetBytes(Sign(method, signed)))
            || long.Parse(signed[^1].Value, CultureInfo.InvariantCulture) < time.GetUtcNow().ToUnixTimeSeconds())
        {
            throw SubsonicException.NotAuthorized();
        }

        expires = DateTimeOffset.FromUnixTimeSeconds(long.Parse(signed[^1].Value, CultureInfo.InvariantCulture));

        return signed[..^1].Select(value => value.Value).ToList();
    }

    /// <summary>
    /// A word that carries these values, good for one <paramref name="subject"/> and for as long as
    /// a link. No value may hold a dot.
    /// </summary>
    public string Seal(string purpose, string subject, params string[] values)
    {
        var expires = (time.GetUtcNow() + Lifetime).ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
        string[] sealedValues = [.. values, expires];
        return string.Join('.', sealedValues.Append(SignWord(purpose, subject, sealedValues)));
    }

    /// <summary>The values of a word made here for this subject and still good, or else null.</summary>
    public IReadOnlyList<string>? Open(string purpose, string subject, string word)
    {
        var parts = word.Split('.');
        if (parts.Length < 2)
        {
            return null;
        }

        var values = parts[..^1];
        var given = Encoding.UTF8.GetBytes(parts[^1]);
        return CryptographicOperations.FixedTimeEquals(given, Encoding.UTF8.GetBytes(SignWord(purpose, subject, values)))
            && long.Parse(values[^1], CultureInfo.InvariantCulture) >= time.GetUtcNow().ToUnixTimeSeconds()
            ? values[..^1]
            : null;
    }

    private string SignWord(string purpose, string subject, IReadOnlyList<string> values) =>
        Sign(purpose, values.Select(value => ("value", value)).Prepend(("subject", subject)));

    /// <summary>The values that name an account in a link.</summary>
    public static (string Name, string Value)[] Of(Account account) =>
        [("user", account.Username), ("account", account.Id)];

    /// <summary>
    /// The account a link names, as it is now: a link outlives what it was made under, so the account
    /// may be gone, and a later one of the same name is not it.
    /// </summary>
    public static async Task<Account> FindAccountAsync(
        IServiceProvider services,
        string username,
        string accountId,
        CancellationToken cancellationToken) =>
        await services.GetRequiredService<IAccounts>().FindAsync(username, cancellationToken).ConfigureAwait(false)
            is { } account && account.Id == accountId
            ? account
            : throw SubsonicException.NotAuthorized();

    // Each part is escaped, so that no value can run into the next and sign for another.
    private string Sign(string method, IEnumerable<(string Name, string Value)> values)
    {
        var text = string.Join('\n', values
            .Select(value => $"{value.Name}={Uri.EscapeDataString(value.Value)}")
            .Prepend(method));
        return Convert.ToHexStringLower(HMACSHA256.HashData(_key, Encoding.UTF8.GetBytes(text)));
    }
}
