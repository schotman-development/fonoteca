using Fonoteca.Library.Browsing;
using Fonoteca.Sdk.MusicBrainz;

namespace Fonoteca.Library.Catalogue.MusicBrainz;

/// <param name="Date">A full date: a release MusicBrainz dates only to a month or a year is not on a day, so it is not on the calendar.</param>
/// <param name="AlbumId">The album the library holds under this title, to open it.</param>
public sealed record CalendarRelease(
    string ReleaseGroupId,
    string Title,
    string Kind,
    DateOnly Date,
    string ArtistId,
    string ArtistName,
    bool IsUpcoming,
    bool IsFollowing,
    bool IsHeld,
    string? AlbumId,
    bool IsWanted);

/// <param name="ArtistsNotYetAsked">Artists MusicBrainz was never asked about, so their releases are not here yet; reading again asks a few more.</param>
public sealed record ReleaseCalendarAnswer(IReadOnlyList<CalendarRelease> Releases, int ArtistsNotYetAsked);

/// <summary>Which of an artist's release groups are on a calendar of days, and as what.</summary>
public static class ReleaseCalendar
{
    public static readonly IReadOnlyList<string> Kinds = ["Album", "EP", "Single", "Live", "Soundtrack", "Compilation"];

    /// <summary>The full date a partial one states, or null where it stops at a month or a year.</summary>
    public static DateOnly? FullDate(string? stated) =>
        stated is { Length: 10 } && DateOnly.TryParseExact(stated, "yyyy-MM-dd", out var date) ? date : null;

    public static IEnumerable<(MusicBrainzReleaseGroup Group, string Kind, DateOnly Date)> OnTheCalendar(
        IEnumerable<MusicBrainzReleaseGroup> groups,
        DateOnly from,
        DateOnly to) =>
        groups
            .Select(group => (Group: group, Kind: Discography.KindOf(group), Date: FullDate(group.FirstReleaseDate)))
            .Where(each => each.Date is { } date && date >= from && date <= to && Kinds.Contains(each.Kind))
            .Select(each => (each.Group, each.Kind, each.Date!.Value));
}
