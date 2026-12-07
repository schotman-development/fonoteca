using System.Text.RegularExpressions;

namespace Fonoteca.Insights.Sources;

/// <summary>What MusicBrainz says of an artist, a release or a release group.</summary>
internal sealed record MusicBrainzEntry(string? Annotation, string? WikidataId, string? ReleaseGroupId = null);

internal sealed partial class MusicBrainz(OutsideHttp http, Uri baseAddress)
{
    public Task<MusicBrainzEntry?> GetArtistAsync(Guid id, CancellationToken cancellationToken) =>
        GetAsync($"artist/{id}?inc=url-rels+annotation", cancellationToken);

    public Task<MusicBrainzEntry?> GetReleaseAsync(Guid id, CancellationToken cancellationToken) =>
        GetAsync($"release/{id}?inc=release-groups+annotation", cancellationToken);

    public Task<MusicBrainzEntry?> GetReleaseGroupAsync(Guid id, CancellationToken cancellationToken) =>
        GetAsync($"release-group/{id}?inc=url-rels+annotation", cancellationToken);

    private async Task<MusicBrainzEntry?> GetAsync(string path, CancellationToken cancellationToken)
    {
        var answer = await http.GetJsonAsync(new Uri(baseAddress, $"ws/2/{path}&fmt=json"), cancellationToken)
            .ConfigureAwait(false);
        if (answer is null)
        {
            return null;
        }

        var wikidata = (answer["relations"] as System.Text.Json.Nodes.JsonArray)?
            .Where(relation => (string?)relation?["type"] == "wikidata")
            .Select(relation => WikidataId.Match((string?)relation?["url"]?["resource"] ?? ""))
            .FirstOrDefault(match => match.Success)?.Value;
        return new MusicBrainzEntry(
            Texts.FromWiki((string?)answer["annotation"]),
            wikidata,
            Guid.TryParse((string?)answer["release-group"]?["id"], out var group) ? group.ToString() : null);
    }

    [GeneratedRegex(@"(?<=^https?://(www\.)?wikidata\.org/(wiki|entity)/)Q[0-9]{1,15}$")]
    private static partial Regex WikidataIdPattern();

    private static Regex WikidataId => WikidataIdPattern();
}
