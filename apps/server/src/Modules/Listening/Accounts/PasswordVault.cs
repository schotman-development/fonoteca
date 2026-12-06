using System.Security.Cryptography;
using System.Text;

namespace Fonoteca.Listening.Accounts;

/// <summary>
/// Seals passwords so they can be read back, as the protocol's token sign-in needs. A sealed
/// password opens only for the account it was sealed for.
/// </summary>
internal sealed class PasswordVault(byte[] key)
{
    public const int KeyBytes = 32;

    private const int NonceBytes = 12;
    private const int TagBytes = 16;

    public byte[] Seal(string accountId, string password)
    {
        var plain = Encoding.UTF8.GetBytes(password);
        var sealedPassword = new byte[NonceBytes + TagBytes + plain.Length];
        var nonce = sealedPassword.AsSpan(0, NonceBytes);
        RandomNumberGenerator.Fill(nonce);
        using var aes = new AesGcm(key, TagBytes);
        aes.Encrypt(
            nonce,
            plain,
            sealedPassword.AsSpan(NonceBytes + TagBytes),
            sealedPassword.AsSpan(NonceBytes, TagBytes),
            Encoding.UTF8.GetBytes(accountId));
        return sealedPassword;
    }

    public string Open(string accountId, byte[] sealedPassword)
    {
        if (sealedPassword.Length < NonceBytes + TagBytes)
        {
            throw new CryptographicException("A stored password is shorter than any sealed one.");
        }

        var plain = new byte[sealedPassword.Length - NonceBytes - TagBytes];
        using var aes = new AesGcm(key, TagBytes);
        aes.Decrypt(
            sealedPassword.AsSpan(0, NonceBytes),
            sealedPassword.AsSpan(NonceBytes + TagBytes),
            sealedPassword.AsSpan(NonceBytes, TagBytes),
            plain,
            Encoding.UTF8.GetBytes(accountId));
        return Encoding.UTF8.GetString(plain);
    }
}
