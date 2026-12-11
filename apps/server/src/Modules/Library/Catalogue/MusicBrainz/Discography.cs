using Fonoteca.Library.Browsing;
using Fonoteca.Sdk.MusicBrainz;

namespace Fonoteca.Library.Catalogue.MusicBrainz;

/// <param name="AlbumId">The album the library holds under this title, to open it.</param>
public sealed record ReleaseRow(
    string ReleaseGroupId,
    string Title,
    string? FirstReleaseDate,
    int? Year,
    string? AlbumId,
    bool IsHeld,
    bool IsWanted);

public sealed record ReleaseKindGroup(string Kind, int Total, int InLibrary, IReadOnlyList<ReleaseRow> Releases);

public sealed record DiscographyAnswer(MusicBrainzState State, IReadOnlyList<ReleaseKindGroup> Groups);

/// <summary>
/// An artist's release groups as MusicBrainz states them, by kind, each marked held where the library holds
/// an album of that title, else wanted where a title is asked for. A title is compared as the library folds
/// it, since the files and MusicBrainz spell a record differently.
/// </summary>
public static class Discography
{
    private static readonly string[] KindOrder = ["Album", "EP", "Single", "Live", "Compilation", "Soundtrack"];

    /// <summary>
    /// Live and Compilation say more than the album they are; any other secondary type (Soundtrack, Remix) is
    /// the kind; else the primary type, and what MusicBrainz has not typed is Other.
    /// </summary>
    public static string KindOf(MusicBrainzReleaseGroup group) =>
        group.SecondaryTypes.FirstOrDefault(type => type is "Live" or "Compilation")
        ?? (group.SecondaryTypes.Count > 0 ? group.SecondaryTypes[0] : null)
        ?? (string.IsNullOrWhiteSpace(group.PrimaryType) ? "Other" : group.PrimaryType);

    public static IReadOnlyList<ReleaseKindGroup> Group(
        IReadOnlyList<MusicBrainzReleaseGroup> releaseGroups,
        IReadOnlyList<AlbumSummary> held,
        IEnumerable<string> wantedTitles)
    {
        var heldByTitle = held.GroupBy(album => Text.Fold(album.Name)).ToDictionary(group => group.Key, group => group.First().Id);
        var wanted = wantedTitles.Select(Text.Fold).ToHashSet();
        return [.. releaseGroups
            .GroupBy(KindOf)
            .OrderBy(group => KindRank(group.Key))
            .ThenBy(group => group.Key, StringComparer.Ordinal)
            .Select(group =>
            {
                var rows = group
                    .Select(release => ToRow(release, heldByTitle, wanted))
                    .OrderByDescending(row => row.IsHeld)
                    .ThenByDescending(row => row.FirstReleaseDate, StringComparer.Ordinal)
                    .ThenBy(row => row.Title, StringComparer.Ordinal)
                    .ToList();
                return new ReleaseKindGroup(group.Key, rows.Count, rows.Count(row => row.IsHeld), rows);
            })];
    }

    private static int KindRank(string kind) => Array.IndexOf(KindOrder, kind) is var rank and >= 0 ? rank : KindOrder.Length;

    private static ReleaseRow ToRow(MusicBrainzReleaseGroup release, Dictionary<string, string> heldByTitle, HashSet<string> wanted)
    {
        var title = Text.Fold(release.Title);
        var albumId = heldByTitle.GetValueOrDefault(title);
        return new ReleaseRow(
            release.Id.ToString(),
            release.Title,
            release.FirstReleaseDate,
            YearOf(release.FirstReleaseDate),
            albumId,
            albumId is not null,
            albumId is null && wanted.Contains(title));
    }

    private static int? YearOf(string? date) =>
        date is { Length: >= 4 } && int.TryParse(date.AsSpan(0, 4), out var year) ? year : null;
}
