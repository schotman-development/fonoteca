using System.Globalization;
using System.Text;

namespace Fonoteca.OpenSubsonic.Browsing;

/// <summary>
/// How the artist lists are cut into letters: a leading article is skipped and accents are
/// ignored. A name that then starts with no letter goes under <c>#</c>.
/// </summary>
public static class NameIndex
{
    /// <summary>Space separated, as clients are told them. Navidrome's default list.</summary>
    public const string IgnoredArticles = "The El La Los Las Le Les Os As O A";

    private const string NoLetter = "#";

    private static readonly string[] Articles = IgnoredArticles.Split(' ');

    public static IEnumerable<IGrouping<string, T>> Group<T>(IEnumerable<T> items, Func<T, string> name) =>
        items
            .Select(item => (Item: item, SortKey: SortKey(name(item))))
            .OrderBy(entry => entry.SortKey, StringComparer.OrdinalIgnoreCase)
            .GroupBy(entry => Letter(entry.SortKey), entry => entry.Item)
            .OrderBy(group => group.Key, StringComparer.Ordinal);

    private static string SortKey(string name)
    {
        var trimmed = name.Trim();
        var article = Array.Find(
            Articles,
            candidate => trimmed.StartsWith($"{candidate} ", StringComparison.OrdinalIgnoreCase));
        var rest = article is null ? trimmed : trimmed[article.Length..].TrimStart();
        return WithoutAccents(rest);
    }

    private static string WithoutAccents(string text) =>
        string.Concat(Normalizable(text).Normalize(NormalizationForm.FormD)
                .Where(character => CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark))
            .Normalize(NormalizationForm.FormC);

    // Normalize throws on half a surrogate pair and on U+FFFE, which a broken tag can hold.
    private static string Normalizable(string text) =>
        string.Concat(text.EnumerateRunes().Where(rune => rune.Value != 0xFFFE));

    private static string Letter(string sortKey) =>
        sortKey.Length > 0 && char.IsLetter(sortKey[0])
            ? char.ToUpperInvariant(sortKey[0]).ToString()
            : NoLetter;
}
