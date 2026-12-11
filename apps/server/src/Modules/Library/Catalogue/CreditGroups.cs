using Fonoteca.Library.Browsing;

namespace Fonoteca.Library.Catalogue;

/// <summary>A song to be placed in a group, with the credits its file states.</summary>
public sealed record CreditedSong(string Id, string Title, int? Disc, int? Track, IReadOnlyList<Credit> Credits);

/// <summary>Songs next to each other that state the same people in the same parts.</summary>
public sealed record CreditGroup(IReadOnlyList<CreditedSong> Songs, IReadOnlyList<Credit> Credits);

/// <summary>
/// The credits of an album by line-up: a run of songs in order that state exactly the same credits
/// is one group, so a bonus disc by other players is a group of its own. Never a group-by: sorting
/// songs into buckets would renumber the album on screen.
/// </summary>
public static class CreditGroups
{
    public static IReadOnlyList<CreditGroup> Of(IReadOnlyList<CreditedSong> songsInOrder)
    {
        var groups = new List<CreditGroup>();
        var run = new List<CreditedSong>();
        foreach (var song in songsInOrder)
        {
            if (run.Count > 0 && !SameCredits(run[0], song))
            {
                groups.Add(Close(run));
                run = [];
            }

            run.Add(song);
        }

        if (run.Count > 0)
        {
            groups.Add(Close(run));
        }

        return groups;
    }

    private static CreditGroup Close(List<CreditedSong> run) =>
        new(run, [.. run[0].Credits
            .DistinctBy(KeyOf)
            .OrderBy(credit => credit.Role, StringComparer.Ordinal)
            .ThenBy(credit => credit.SubRole, StringComparer.Ordinal)
            .ThenBy(credit => credit.Artist.Name, StringComparer.Ordinal)]);

    private static bool SameCredits(CreditedSong first, CreditedSong second) =>
        first.Credits.Select(KeyOf).ToHashSet().SetEquals(second.Credits.Select(KeyOf));

    private static (string Role, string? SubRole, string ArtistId) KeyOf(Credit credit) =>
        (credit.Role, credit.SubRole, credit.Artist.Id);
}
