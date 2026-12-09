using System.Text;

namespace Fonoteca.Acquisition.Download;

/// <summary>Text a provider sent, made fit to keep: PostgreSQL refuses NUL, and nobody reads a page of it.</summary>
internal static class ProviderText
{
    public const int MaximumLength = 500;

    public static string Clean(string text)
    {
        var kept = new StringBuilder(Math.Min(text.Length, MaximumLength));
        foreach (var rune in text.EnumerateRunes())
        {
            if (Rune.IsControl(rune) || rune.Value == 0xFFFD)
            {
                continue;
            }

            if (kept.Length + rune.Utf16SequenceLength > MaximumLength)
            {
                break;
            }

            kept.Append(rune.ToString());
        }

        return kept.ToString().Trim();
    }
}
