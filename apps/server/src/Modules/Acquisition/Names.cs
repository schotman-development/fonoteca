using System.Globalization;
using System.Text;

namespace Fonoteca.Acquisition;

/// <summary>Artist and album names as people and providers spell them, made comparable.</summary>
internal static class Names
{
    public const int MaximumLength = 200;

    /// <summary>Alike but for case and accents.</summary>
    public static string Fold(string name)
    {
        var folded = new StringBuilder(name.Length);
        foreach (var character in name.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)
            {
                folded.Append(char.ToLowerInvariant(character));
            }
        }

        return folded.ToString().Normalize(NormalizationForm.FormC).Trim();
    }

    /// <summary>Fit to keep: not blank, not long, and nothing PostgreSQL refuses or a person cannot see.</summary>
    public static bool IsUsable(string? name) =>
        !string.IsNullOrWhiteSpace(name) && name.Trim().Length <= MaximumLength && !name.Any(char.IsControl);
}
