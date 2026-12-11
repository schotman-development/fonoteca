using System.Text.Json.Nodes;
using Fonoteca.Sdk.MusicBrainz;

namespace Fonoteca.Insights.Sources;

/// <summary>
/// Asks MusicBrainz's web service (WS/2) for artists, releases, works and release searches and reads the
/// answers into the Sdk's records. It keeps nothing: <see cref="MusicBrainzStore"/> does.
/// </summary>
internal sealed class MusicBrainzCatalogue(OutsideHttp http, Uri baseAddress)
{
    private const int BrowsePageSize = 100;

    // A discography of more than this many pages is not one a person browses; asking on would spend a
    // second of the gate on each page for nothing anyone sees.
    private const int MostBrowsePages = 20;

    private const int SearchLimit = 25;

    public async Task<MusicBrainzArtist?> GetArtistAsync(Guid id, CancellationToken cancellationToken)
    {
        var artist = await GetAsync($"artist/{id}?inc=aliases+url-rels+artist-rels+label-rels+genres+tags+ratings", cancellationToken).ConfigureAwait(false);
        if (artist is null)
        {
            return null;
        }

        var groups = await BrowseReleaseGroupsAsync(id, cancellationToken).ConfigureAwait(false);
        return ReadArtist(artist, groups);
    }

    public async Task<MusicBrainzRelease?> GetReleaseAsync(Guid id, CancellationToken cancellationToken) =>
        await GetAsync($"release/{id}?inc=recordings+artist-credits+release-groups", cancellationToken).ConfigureAwait(false)
            is { } release ? ReadRelease(release) : null;

    public async Task<MusicBrainzWork?> GetWorkAsync(Guid id, CancellationToken cancellationToken) =>
        await GetAsync($"work/{id}?inc=recording-rels+artist-rels", cancellationToken).ConfigureAwait(false)
            is { } work ? ReadWork(work) : null;

    public async Task<IReadOnlyList<MusicBrainzReleaseHit>> SearchReleasesAsync(string query, CancellationToken cancellationToken)
    {
        var answer = await GetAsync($"release?query={Uri.EscapeDataString(query)}&limit={SearchLimit}", cancellationToken)
            .ConfigureAwait(false);
        return [.. Items(answer, "releases").Select(ReadHit).OfType<MusicBrainzReleaseHit>()];
    }

    private async Task<List<JsonNode>> BrowseReleaseGroupsAsync(Guid artistId, CancellationToken cancellationToken)
    {
        var groups = new List<JsonNode>();
        for (var page = 0; page < MostBrowsePages; page++)
        {
            var answer = await GetAsync(
                    $"release-group?artist={artistId}&limit={BrowsePageSize}&offset={page * BrowsePageSize}",
                    cancellationToken)
                .ConfigureAwait(false);
            var pageGroups = Items(answer, "release-groups").ToList();
            groups.AddRange(pageGroups);
            if (pageGroups.Count == 0 || groups.Count >= ((int?)answer?["release-group-count"] ?? 0))
            {
                break;
            }
        }

        return groups;
    }

    private async Task<JsonNode?> GetAsync(string path, CancellationToken cancellationToken)
    {
        var separator = path.Contains('?', StringComparison.Ordinal) ? '&' : '?';
        try
        {
            return await http.GetJsonAsync(new Uri(baseAddress, $"ws/2/{path}{separator}fmt=json"), cancellationToken)
                .ConfigureAwait(false);
        }
        catch (SourceUnavailableException unavailable)
        {
            throw new MusicBrainzUnavailableException(unavailable.Message, unavailable);
        }
    }

    private static MusicBrainzArtist ReadArtist(JsonNode artist, List<JsonNode> groups) => new(
        Id: ReadId(artist) ?? throw Unreadable("artist"),
        Name: Text(artist["name"]) ?? "",
        SortName: Text(artist["sort-name"]),
        Type: Text(artist["type"]),
        Disambiguation: Text(artist["disambiguation"]),
        Country: Text(artist["country"]),
        Area: Text(artist["area"]?["name"]),
        Begin: Text(artist["life-span"]?["begin"]),
        End: Text(artist["life-span"]?["end"]),
        Ended: (bool?)artist["life-span"]?["ended"] ?? false,
        Aliases: [.. Items(artist, "aliases").Select(alias => new MusicBrainzAlias(
            Text(alias["name"]) ?? "",
            Text(alias["sort-name"]),
            Text(alias["locale"]),
            Text(alias["type"]),
            (bool?)alias["primary"] ?? false))],
        Links: [.. Relations(artist, "url")
            .Select(relation => (Type: Text(relation["type"]), Url: Text(relation["url"]?["resource"]), Ended: (bool?)relation["ended"] ?? false))
            .Where(link => link.Type is not null && link.Url is not null)
            .Select(link => new MusicBrainzLink(link.Type!, link.Url!, link.Ended))],
        Relations: ReadArtistRelations(artist),
        ReleaseGroups: [.. groups.Select(ReadReleaseGroup).OfType<MusicBrainzReleaseGroup>()],
        Gender: Text(artist["gender"]),
        BeginArea: Text(artist["begin-area"]?["name"]),
        Ipis: [.. Items(artist, "ipis").Select(ipi => Text(ipi)).OfType<string>()],
        Rating: artist["rating"]?["value"] is JsonNode value && (double?)value is { } stars
            ? new MusicBrainzRating(stars, (int?)artist["rating"]?["votes-count"] ?? 0)
            : null,
        Tags: ReadTags(artist, "tags"),
        Genres: ReadTags(artist, "genres"),
        LabelRelations: ReadLabelRelations(artist));

    private static MusicBrainzReleaseGroup? ReadReleaseGroup(JsonNode group) => ReadId(group) is { } id
        ? new MusicBrainzReleaseGroup(
            id,
            Text(group["title"]) ?? "",
            Text(group["primary-type"]),
            [.. Items(group, "secondary-types").Select(type => Text(type)).OfType<string>()],
            Text(group["first-release-date"]))
        : null;

    private static MusicBrainzRelease ReadRelease(JsonNode release) => new(
        Id: ReadId(release) ?? throw Unreadable("release"),
        Title: Text(release["title"]) ?? "",
        ReleaseGroupId: ReadId(release["release-group"]),
        ReleaseGroupType: Text(release["release-group"]?["primary-type"]),
        ArtistCredit: ReadCredit(release["artist-credit"]),
        Status: Text(release["status"]),
        Date: Text(release["date"]),
        Country: Text(release["country"]),
        Barcode: Text(release["barcode"]),
        Media: [.. Items(release, "media").Select((medium, index) => new MusicBrainzMedium(
            (int?)medium["position"] ?? index + 1,
            Text(medium["format"]),
            Text(medium["title"]),
            [.. Items(medium, "tracks").Select((track, place) => new MusicBrainzTrack(
                (int?)track["position"] ?? place + 1,
                Text(track["number"]),
                Text(track["title"]) ?? "",
                (int?)track["length"],
                ReadId(track["recording"])))]))]);

    private static MusicBrainzWork ReadWork(JsonNode work) => new(
        Id: ReadId(work) ?? throw Unreadable("work"),
        Title: Text(work["title"]) ?? "",
        Type: Text(work["type"]),
        Languages: [.. Items(work, "languages").Select(language => Text(language)).OfType<string>()],
        Writers: ReadArtistRelations(work),
        Recordings: [.. Relations(work, "recording")
            .Select(relation => relation["recording"])
            .Select(recording => (Id: ReadId(recording), Recording: recording))
            .Where(pair => pair.Id is not null)
            .Select(pair => new MusicBrainzWorkRecording(pair.Id!.Value, Text(pair.Recording!["title"]) ?? "", (int?)pair.Recording["length"]))]);

    private static MusicBrainzReleaseHit? ReadHit(JsonNode hit) => ReadId(hit) is { } id
        ? new MusicBrainzReleaseHit(
            id,
            Text(hit["title"]) ?? "",
            ReadCredit(hit["artist-credit"]),
            Text(hit["date"]),
            Text(hit["country"]),
            (int?)hit["track-count"],
            (int?)hit["score"] ?? 0,
            ReadId(hit["release-group"]))
        : null;

    private static List<MusicBrainzArtistRelation> ReadArtistRelations(JsonNode entity) =>
    [
        .. Relations(entity, "artist")
            .Select(relation => (Relation: relation, Id: ReadId(relation["artist"])))
            .Where(pair => pair.Id is not null && Text(pair.Relation["type"]) is not null)
            .Select(pair => new MusicBrainzArtistRelation(
                Text(pair.Relation["type"])!,
                Text(pair.Relation["direction"]) ?? "forward",
                pair.Id!.Value,
                Text(pair.Relation["artist"]?["name"]) ?? "",
                Text(pair.Relation["begin"]),
                Text(pair.Relation["end"]),
                ReadAttributes(pair.Relation))),
    ];

    private static List<MusicBrainzLabelRelation> ReadLabelRelations(JsonNode artist) =>
    [
        .. Relations(artist, "label")
            .Select(relation => (Relation: relation, Id: ReadId(relation["label"])))
            .Where(pair => pair.Id is not null && Text(pair.Relation["type"]) is not null)
            .Select(pair => new MusicBrainzLabelRelation(
                Text(pair.Relation["type"])!,
                Text(pair.Relation["direction"]) ?? "forward",
                pair.Id!.Value,
                Text(pair.Relation["label"]?["name"]) ?? "",
                Text(pair.Relation["begin"]),
                Text(pair.Relation["end"]),
                ReadAttributes(pair.Relation))),
    ];

    private static List<string> ReadAttributes(JsonNode relation) =>
        [.. Items(relation, "attributes").Select(attribute => Text(attribute)).OfType<string>()];

    private static List<MusicBrainzTag> ReadTags(JsonNode artist, string name) =>
        [.. Items(artist, name)
            .Select(tag => (Name: Text(tag["name"]), Count: (int?)tag["count"] ?? 0))
            .Where(tag => tag.Name is not null)
            .Select(tag => new MusicBrainzTag(tag.Name!, tag.Count))
            .OrderByDescending(tag => tag.Count)
            .ThenBy(tag => tag.Name, StringComparer.Ordinal)];

    private static IEnumerable<JsonNode> Relations(JsonNode entity, string targetType) =>
        Items(entity, "relations").Where(relation => Text(relation["target-type"]) == targetType);

    private static IEnumerable<JsonNode> Items(JsonNode? parent, string name) =>
        parent?[name] is JsonArray array ? array.OfType<JsonNode>() : [];

    /// <summary>MusicBrainz sends <c>""</c> for absent text, which is no text.</summary>
    private static string? Text(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<string>(out var text) && !string.IsNullOrWhiteSpace(text) ? text : null;

    private static Guid? ReadId(JsonNode? node) => Guid.TryParse(Text(node?["id"]), out var id) ? id : null;

    private static string? ReadCredit(JsonNode? credit) => credit is JsonArray names
        ? NullIfBlank(string.Concat(names.Select(name => (Text(name?["name"]) ?? "") + (string?)name?["joinphrase"])))
        : null;

    private static string? NullIfBlank(string text) => string.IsNullOrWhiteSpace(text) ? null : text;

    private static MusicBrainzUnavailableException Unreadable(string kind) => new($"MusicBrainz sent a {kind} with no id.");
}
