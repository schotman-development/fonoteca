namespace Fonoteca.Insights.Sources;

internal static class Texts
{
    /// <summary>What a client is shown from somebody else's service holds no more than this.</summary>
    public const int Longest = 10_000;

    /// <summary>Null for no text; the text trimmed and cut at <see cref="Longest"/> otherwise.</summary>
    public static string? Clean(string? text)
    {
        var trimmed = text?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed.Length > Longest ? trimmed[..Longest] : trimmed;
    }
}
