using System.Text;
using Fonoteca.Listening.Accounts;
using Fonoteca.OpenSubsonic.Protocol;

namespace Fonoteca.OpenSubsonic.Authentication;

/// <summary>
/// The protocol's four ways of signing in: <c>apiKey</c>, <c>u</c> with <c>t</c> and <c>s</c>, and
/// <c>u</c> with <c>p</c> in clear or as <c>enc:</c> hex.
/// </summary>
public sealed class SubsonicAuthentication(IAccountAuthentication accounts, SignInLimiter limiter)
{
    private const string HexPrefix = "enc:";

    private static readonly string[] PasswordParameters = ["u", "p", "t", "s"];

    public Task<Account> SignInAsync(
        SubsonicParameters parameters,
        string address,
        CancellationToken cancellationToken) =>
        parameters.Has("apiKey")
            ? WithApiKeyAsync(parameters, cancellationToken)
            : WithPasswordAsync(parameters, address, cancellationToken);

    // Not limited: a key is random, so there is nothing to guess.
    private async Task<Account> WithApiKeyAsync(SubsonicParameters parameters, CancellationToken cancellationToken)
    {
        if (PasswordParameters.Any(parameters.Has))
        {
            throw Conflicting();
        }

        return await accounts.FindByApiKeyAsync(parameters.Find("apiKey")!, cancellationToken).ConfigureAwait(false)
            ?? throw new SubsonicException(SubsonicErrorCode.InvalidApiKey, "Invalid API key.");
    }

    private async Task<Account> WithPasswordAsync(
        SubsonicParameters parameters,
        string address,
        CancellationToken cancellationToken)
    {
        var username = parameters.Require("u");
        var check = Credentials(parameters, username, cancellationToken);
        var key = $"{address}\n{username.ToUpperInvariant()}";

        // A locked-out attempt gets the same answer as a wrong password, so it reveals nothing.
        return await limiter.CheckAsync(key, check, cancellationToken).ConfigureAwait(false)
            ?? throw new SubsonicException(SubsonicErrorCode.WrongCredentials, "Wrong username or password.");
    }

    private Func<Task<Account?>> Credentials(
        SubsonicParameters parameters,
        string username,
        CancellationToken cancellationToken)
    {
        var usesToken = parameters.Has("t") || parameters.Has("s");
        if (parameters.Has("p"))
        {
            if (usesToken)
            {
                throw Conflicting();
            }

            var password = DecodePassword(parameters.Require("p"));
            return () => accounts.VerifyPasswordAsync(username, password, cancellationToken);
        }

        if (!usesToken)
        {
            throw SubsonicException.MissingParameter("p, or t and s");
        }

        var token = parameters.Require("t");
        var salt = parameters.Require("s");
        return () => accounts.VerifyTokenAsync(username, token, salt, cancellationToken);
    }

    /// <summary>A password as the protocol sends one: in clear, or as <c>enc:</c> and hex.</summary>
    internal static string DecodePassword(string password)
    {
        if (!password.StartsWith(HexPrefix, StringComparison.Ordinal))
        {
            return password;
        }

        try
        {
            return Encoding.UTF8.GetString(Convert.FromHexString(password.AsSpan(HexPrefix.Length)));
        }
        catch (FormatException)
        {
            // Not hex after all, so a password that happens to start with the prefix.
            return password;
        }
    }

    private static SubsonicException Conflicting() => new(
        SubsonicErrorCode.ConflictingAuthenticationMechanisms,
        "Multiple conflicting authentication mechanisms provided.");
}
