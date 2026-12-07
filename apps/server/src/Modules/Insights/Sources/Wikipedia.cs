namespace Fonoteca.Insights.Sources;

internal sealed record WikipediaSummary(string Text, string Url);

/// <summary>The English article of what Wikidata names: its introduction and its page.</summary>
internal sealed class Wikipedia(OutsideHttp http, Uri wikidata, Uri wikipedia)
{
    public async Task<WikipediaSummary?> FindAsync(string wikidataId, CancellationToken cancellationToken)
    {
        var entity = await http.GetJsonAsync(
                new Uri(wikidata, $"wiki/Special:EntityData/{wikidataId}.json"),
                cancellationToken)
            .ConfigureAwait(false);
        var title = (string?)entity?["entities"]?[wikidataId]?["sitelinks"]?["enwiki"]?["title"];
        if (string.IsNullOrWhiteSpace(title))
        {
            return null;
        }

        // A title is somebody else's text: it names a page and is never part of the path's shape.
        var summary = await http.GetJsonAsync(
                new Uri(wikipedia, $"api/rest_v1/page/summary/{Uri.EscapeDataString(title.Replace(' ', '_'))}"),
                cancellationToken)
            .ConfigureAwait(false);
        var page = (string?)summary?["content_urls"]?["desktop"]?["page"];
        return (string?)summary?["type"] is "standard"
            && Texts.Clean((string?)summary["extract"]) is { } text
            && page is not null
            && page.StartsWith(wikipedia.GetLeftPart(UriPartial.Authority) + "/", StringComparison.Ordinal)
                ? new WikipediaSummary(text, page)
                : null;
    }
}
