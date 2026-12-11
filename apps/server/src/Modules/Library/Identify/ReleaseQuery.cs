using System.Text;

namespace Fonoteca.Library.Identify;

/// <summary>The searches a person's words and a folder's tags become, in the Lucene syntax MusicBrainz takes.</summary>
public static class ReleaseQuery
{
    private const string Special = "+-&|!(){}[]^\"~*?:\\/";

    /// <summary>What the folder's own tags name; null where they name no album.</summary>
    public static string? ForTags(string? album, string? artist)
    {
        if (string.IsNullOrWhiteSpace(album))
        {
            return null;
        }

        var query = $"release:\"{Escape(album.Trim())}\"";
        return string.IsNullOrWhiteSpace(artist) ? query : $"{query} AND artist:\"{Escape(artist.Trim())}\"";
    }

    /// <summary>Every word has to be in the title or the artist; null where there are no words.</summary>
    public static string? ForWords(string text)
    {
        var words = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(Escape).ToList();
        return words.Count == 0
            ? null
            : string.Join(" AND ", words.Select(word => $"(release:{word} OR artist:{word})"));
    }

    private static string Escape(string text)
    {
        var escaped = new StringBuilder();
        foreach (var character in text)
        {
            if (Special.Contains(character))
            {
                escaped.Append('\\');
            }

            escaped.Append(character);
        }

        return escaped.ToString();
    }
}
