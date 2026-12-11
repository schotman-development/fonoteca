using System.Text.RegularExpressions;

namespace Fonoteca.Library.Works;

/// <summary>
/// The kind of a work where its title states it ("Symphony No. 5"). No tag names a kind, and a title that
/// does not state one ("Autumn Leaves") has none: guessing "Song" would be a claim nobody made.
/// </summary>
internal static partial class WorkKind
{
    private static readonly string[] Kinds =
    [
        "Symphony", "Concerto", "Sonata", "Suite", "Quartet", "Quintet", "Trio", "Overture", "Opera", "Mass",
        "Requiem", "Prelude", "Fugue", "Etude", "Nocturne", "Cantata", "Oratorio", "Rhapsody", "Serenade", "Partita",
    ];

    public static string? Of(string title)
    {
        var words = NotLetters().Split(Text.Fold(title));
        return Kinds.FirstOrDefault(kind => words.Contains(kind.ToLowerInvariant()));
    }

    [GeneratedRegex(@"[^\p{L}]+")]
    private static partial Regex NotLetters();
}
