using Fonoteca.Listening.Accounts;

namespace Fonoteca.Listening;

/// <summary>
/// Where the key that seals the passwords comes from. Exactly one of the two is set; a key file is what
/// systemd credentials and container secrets supply, so it is the one to use.
/// </summary>
public sealed class ListeningOptions
{
    /// <summary>The path of a file holding the key as base64.</summary>
    public string? PasswordKeyFile { get; set; }

    /// <summary>The key itself as base64.</summary>
    public string? PasswordKey { get; set; }

    /// <summary>Where ListenBrainz is, as a web address.</summary>
    public string ListenBrainzUrl { get; set; } = "https://api.listenbrainz.org/";

    internal byte[] ReadPasswordKey()
    {
        if ((PasswordKeyFile is null) == (PasswordKey is null))
        {
            throw new InvalidOperationException(
                "Set exactly one of Listening:PasswordKeyFile and Listening:PasswordKey: the key that seals the passwords.");
        }

        // A file ends with a newline, but base64 with a space inside is not base64: the parser would skip it.
        var text = (PasswordKey ?? File.ReadAllText(PasswordKeyFile!)).Trim();
        var key = new byte[PasswordVault.KeyBytes];
        if (text.Any(char.IsWhiteSpace) || !Convert.TryFromBase64String(text, key, out var written) || written != key.Length)
        {
            throw new InvalidOperationException(
                $"The password key is not {PasswordVault.KeyBytes} bytes as base64. Make one with: openssl rand -base64 32");
        }

        return key;
    }
}
