using System.Security.Cryptography;
using System.Text;

namespace Fonoteca.Plugins.Storage;

/// <summary>
/// Seals a plugin's secret settings. A sealed value opens only for the plugin and setting it was sealed
/// for, so a copied row is no use under another name.
/// </summary>
internal sealed class SettingsVault(byte[]? key)
{
    private const int NonceBytes = 12;
    private const int TagBytes = 16;

    public bool CanSeal => key is not null;

    public byte[] Seal(string pluginId, string name, string secret)
    {
        var plain = Encoding.UTF8.GetBytes(secret);
        var sealedValue = new byte[NonceBytes + TagBytes + plain.Length];
        var nonce = sealedValue.AsSpan(0, NonceBytes);
        RandomNumberGenerator.Fill(nonce);
        using var aes = new AesGcm(Key(), TagBytes);
        aes.Encrypt(nonce, plain, sealedValue.AsSpan(NonceBytes + TagBytes), sealedValue.AsSpan(NonceBytes, TagBytes), Context(pluginId, name));
        return sealedValue;
    }

    public string Open(string pluginId, string name, byte[] sealedValue)
    {
        if (sealedValue.Length < NonceBytes + TagBytes)
        {
            throw new CryptographicException("A stored secret is shorter than any sealed one.");
        }

        var plain = new byte[sealedValue.Length - NonceBytes - TagBytes];
        using var aes = new AesGcm(Key(), TagBytes);
        aes.Decrypt(
            sealedValue.AsSpan(0, NonceBytes),
            sealedValue.AsSpan(NonceBytes + TagBytes),
            sealedValue.AsSpan(NonceBytes, TagBytes),
            plain,
            Context(pluginId, name));
        return Encoding.UTF8.GetString(plain);
    }

    private byte[] Key() => key ?? throw new InvalidOperationException("There is no plugin secret key.");

    private static byte[] Context(string pluginId, string name) => Encoding.UTF8.GetBytes($"{pluginId}\0{name}");
}
