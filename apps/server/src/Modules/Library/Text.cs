using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Fonoteca.Library;

internal static class Text
{
    private const int HashBytes = 16;

    /// <summary>
    /// Text that normalisation and PostgreSQL both take: a NUL, a noncharacter or half a surrogate
    /// pair, which a tag, a file name or a client can hold, becomes U+FFFD.
    /// </summary>
    public static string Askable(string text)
    {
        var askable = new StringBuilder(text.Length);
        foreach (var rune in text.EnumerateRunes())
        {
            var isText = rune.Value != 0 && (rune.Value & 0xFFFE) != 0xFFFE && rune.Value is < 0xFDD0 or > 0xFDEF;
            askable.Append(isText ? rune.ToString() : "\uFFFD");
        }

        return askable.ToString();
    }

    public static string[] Askable(IReadOnlyList<string> texts) => texts.Select(Askable).ToArray();

    /// <summary>What text is compared, sorted and searched by: no case and no accents.</summary>
    public static string Fold(string text)
    {
        var folded = new StringBuilder(text.Length);
        foreach (var character in Askable(text).Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)
            {
                folded.Append(char.ToLowerInvariant(character));
            }
        }

        return folded.ToString().Normalize(NormalizationForm.FormC).Trim();
    }

    public static string[] Words(string text) => Fold(text).Split(' ', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>A short name that is the same wherever and whenever these parts are hashed.</summary>
    public static string Hash(params string[] parts) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\0', parts))).AsSpan(0, HashBytes));
}
