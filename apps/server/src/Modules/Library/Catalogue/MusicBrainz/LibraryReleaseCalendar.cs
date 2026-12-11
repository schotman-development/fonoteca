using Fonoteca.Library.Browsing;
using Fonoteca.Sdk.MusicBrainz;

namespace Fonoteca.Library.Catalogue.MusicBrainz;

public interface ILibraryReleaseCalendar
{
    Task<ReleaseCalendarAnswer> GetAsync(ReleaseCalendarQuery query, CancellationToken cancellationToken);
}

/// <param name="FollowedNames">As typed; compared as the library folds names.</param>
/// <param name="Wanted">What the caller wants; only what is by an artist counts.</param>
public sealed record ReleaseCalendarQuery(
    MusicScope Scope,
    IReadOnlyCollection<string> FollowedNames,
    IReadOnlyCollection<WantedRelease> Wanted,
    DateOnly From,
    DateOnly To,
    DateOnly Today);

/// <summary>
/// The release groups MusicBrainz dates inside a span, by the artists the library holds an album of or the caller
/// follows (and holds a song of, since the artist's MusicBrainz id comes from the files). It answers at once from what
/// is kept: asking MusicBrainz is a second an artist, so a read asks at most <see cref="MostAskedPerRead"/> and says
/// how many are left. Kept answers older than <see cref="StaleAfter"/> are asked again the same way, because a new
/// record is a new release group.
/// </summary>
internal sealed class LibraryReleaseCalendar(ILibraryCatalogue catalogue, IMusicBrainz musicBrainz, TimeProvider clock) : ILibraryReleaseCalendar
{
    public const int MostAskedPerRead = 3;
    public static readonly TimeSpan StaleAfter = TimeSpan.FromDays(7);

    public async Task<ReleaseCalendarAnswer> GetAsync(ReleaseCalendarQuery query, CancellationToken cancellationToken)
    {
        var followed = query.FollowedNames.Select(Text.Fold).ToHashSet();
        var artists = (await catalogue.GetArtistsAsync(query.Scope, cancellationToken).ConfigureAwait(false))
            .Where(artist => Guid.TryParse(artist.MusicBrainzId, out _) && (artist.AlbumCount > 0 || followed.Contains(Text.Fold(artist.Name))))
            .Select(artist => (Summary: artist, Id: Guid.Parse(artist.MusicBrainzId!), IsFollowing: followed.Contains(Text.Fold(artist.Name))))
            .OrderByDescending(artist => artist.IsFollowing)
            .ThenBy(artist => artist.Summary.Name, StringComparer.Ordinal)
            .ToList();

        var known = new Dictionary<Guid, MusicBrainzArtist?>();
        var neverAsked = new HashSet<Guid>();
        var stale = new List<Guid>();
        foreach (var artist in artists)
        {
            var kept = await musicBrainz.FindKeptArtistAsync(artist.Id, cancellationToken).ConfigureAwait(false);
            known[artist.Id] = kept?.Artist;
            if (kept is null)
            {
                neverAsked.Add(artist.Id);
            }
            else if (clock.GetUtcNow() - kept.AskedAt > StaleAfter)
            {
                stale.Add(artist.Id);
            }
        }

        // Artists are in followed-first order; those never asked come before those merely old.
        foreach (var id in neverAsked.Concat(stale).Take(MostAskedPerRead).ToList())
        {
            if (!await AskAsync(id, known, cancellationToken).ConfigureAwait(false))
            {
                break;
            }

            neverAsked.Remove(id);
        }

        var releases = new List<CalendarRelease>();
        foreach (var artist in artists.Where(artist => known.GetValueOrDefault(artist.Id) is not null))
        {
            releases.AddRange(await ReleasesOfAsync(query, artist.Summary, artist.IsFollowing, known[artist.Id]!, cancellationToken).ConfigureAwait(false));
        }

        return new ReleaseCalendarAnswer(
            [.. releases.OrderBy(release => release.Date).ThenBy(release => release.Title, StringComparer.Ordinal)],
            neverAsked.Count);
    }

    /// <summary>False where MusicBrainz is down, which is down for the rest of the read too.</summary>
    private async Task<bool> AskAsync(Guid id, Dictionary<Guid, MusicBrainzArtist?> known, CancellationToken cancellationToken)
    {
        try
        {
            known[id] = await musicBrainz.AskArtistAgainAsync(id, cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (MusicBrainzUnavailableException)
        {
            return false;
        }
    }

    private async Task<IEnumerable<CalendarRelease>> ReleasesOfAsync(
        ReleaseCalendarQuery query,
        ArtistSummary artist,
        bool isFollowing,
        MusicBrainzArtist facts,
        CancellationToken cancellationToken)
    {
        var inSpan = ReleaseCalendar.OnTheCalendar(facts.ReleaseGroups, query.From, query.To).ToList();
        if (inSpan.Count == 0)
        {
            return [];
        }

        var held = (await catalogue.FindArtistAsync(artist.Id, query.Scope, cancellationToken).ConfigureAwait(false))?.Albums ?? [];
        var heldByTitle = held.GroupBy(album => Text.Fold(album.Name)).ToDictionary(group => group.Key, group => group.First().Id);
        var wanted = query.Wanted.Where(release => Text.Fold(release.Artist) == Text.Fold(artist.Name)).Select(release => Text.Fold(release.Title)).ToHashSet();
        return inSpan.Select(each =>
        {
            var title = Text.Fold(each.Group.Title);
            var albumId = heldByTitle.GetValueOrDefault(title);
            return new CalendarRelease(
                each.Group.Id.ToString(),
                each.Group.Title,
                each.Kind,
                each.Date,
                artist.Id,
                artist.Name,
                each.Date > query.Today,
                isFollowing,
                albumId is not null,
                albumId,
                albumId is null && wanted.Contains(title));
        });
    }
}
