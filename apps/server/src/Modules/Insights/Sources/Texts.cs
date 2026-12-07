using System.Text.RegularExpressions;

namespace Fonoteca.Insights.Sources;

internal static partial class Texts
{
    /// <summary>What a client is shown from somebody else's service holds no more than this.</summary>
    public const int Longest = 10_000;

    /// <summary>Null for no text; the text trimmed and cut at <see cref="Longest"/> otherwise.</summary>
    public static string? Clean(string? text)
    {
        var trimmed = text?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed.Length > Longest ? trimmed[..Longest] : trimmed;
    }

    /// <summary>
    /// MusicBrainz stores annotations in its wiki markup; a client shows plain text, so quotes for bold and
    /// italic go, headings lose their equals signs, <c>[address|label]</c> becomes its label, and list stars
    /// become dashes.
    /// </summary>
    public static string? FromWiki(string? markup)
    {
        if (markup is null)
        {
            return null;
        }

        var text = WikiLink().Replace(markup, match => match.Groups["label"].Success ? match.Groups["label"].Value : match.Groups["target"].Value);
        text = WikiQuotes().Replace(text, "");
        text = WikiHeading().Replace(text, "${title}");
        text = WikiBullet().Replace(text, "- ");
        return Clean(text);
    }

    [GeneratedRegex(@"\[(?<target>[^\]|\s]+)(?:\s*\|\s*(?<label>[^\]]*))?\]")]
    private static partial Regex WikiLink();

    [GeneratedRegex("'{2,5}")]
    private static partial Regex WikiQuotes();

    [GeneratedRegex(@"^=+\s*(?<title>.*?)\s*=+\s*$", RegexOptions.Multiline)]
    private static partial Regex WikiHeading();

    [GeneratedRegex(@"^\*+\s*", RegexOptions.Multiline)]
    private static partial Regex WikiBullet();
}
