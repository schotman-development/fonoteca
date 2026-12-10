namespace Fonoteca.Plugins;

/// <summary>
/// Where plugins are, and the key that seals their secret settings. At most one of the two key settings is
/// set; a key file is what systemd credentials and container secrets supply, so it is the one to use.
/// </summary>
public sealed class PluginsOptions
{
    /// <summary>
    /// A folder with one folder to a plugin, each holding <c>&lt;folder&gt;.dll</c> and what it needs.
    /// None where it is not set.
    /// </summary>
    public string? Path { get; set; }

    /// <summary>The path of a file holding the key as base64.</summary>
    public string? SecretKeyFile { get; set; }

    /// <summary>The key itself as base64.</summary>
    public string? SecretKey { get; set; }

    internal const int KeyBytes = 32;

    /// <summary>Null where there is no key: secrets are then refused rather than kept in the clear.</summary>
    internal byte[]? ReadSecretKey()
    {
        if (SecretKeyFile is not null && SecretKey is not null)
        {
            throw new InvalidOperationException("Set only one of Plugins:SecretKeyFile and Plugins:SecretKey.");
        }

        if ((SecretKey ?? (SecretKeyFile is null ? null : File.ReadAllText(SecretKeyFile))) is not { } text)
        {
            return null;
        }

        text = text.Trim();
        var key = new byte[KeyBytes];
        if (text.Any(char.IsWhiteSpace) || !Convert.TryFromBase64String(text, key, out var written) || written != key.Length)
        {
            throw new InvalidOperationException(
                $"The plugin secret key is not {KeyBytes} bytes as base64. Make one with: openssl rand -base64 32");
        }

        return key;
    }
}
