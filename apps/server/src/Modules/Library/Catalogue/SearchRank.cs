namespace Fonoteca.Library.Catalogue;

/// <summary>How well a title answers a text: its own name, then a start of it, then anything else that holds every word.</summary>
public static class SearchRank
{
    public static int Of(string title, string text)
    {
        var folded = Text.Fold(title);
        var asked = Text.Fold(text);
        return folded == asked ? 0 : folded.StartsWith(asked, StringComparison.Ordinal) ? 1 : 2;
    }
}
