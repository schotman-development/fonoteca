using System.Security.Cryptography;
using System.Text;

namespace Fonoteca.Listening.Accounts;

/// <summary>
/// Tokens and keys are random and long, so a fast hash is enough to keep them: nobody can guess
/// the input from the hash, and a leaked table opens nothing.
/// </summary>
internal static class Secrets
{
    private const int RandomBytes = 32;

    public static string Make(string prefix) =>
        prefix + Convert.ToBase64String(RandomNumberGenerator.GetBytes(RandomBytes))
            .Replace('+', '-').Replace('/', '_').TrimEnd('=');

    public static string Hash(string secret) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(secret)));
}
