using Fonoteca.Data;
using Fonoteca.Domain.Abstractions;
using Fonoteca.Domain.Catalogue;
using Microsoft.EntityFrameworkCore;

namespace Fonoteca.Api.Subsonic;

/// <summary>
/// <c>fonotecaArtistRelations</c>, version 1 (client issue #118): the members of
/// a group, the groups of a person, and the albums by others that hold a song
/// the artist wrote.
/// </summary>
/// <remarks>
/// <b>Members come from MusicBrainz and are asked when a client opens the
/// artist</b>, not by a sweep: the artist stage's lookup is already stamped for
/// every artist it described, so widening it would be invisible, and a sweep over
/// three thousand artists would spend the rate limit on pages nobody opens.
/// <c>MembershipsLookupUtc</c> is the "we asked" stamp (a week where nothing was
/// found, for good otherwise), and the extension never fails the page: a
/// MusicBrainz that does not answer in time serves what is stored.
///
/// <b>Covers are the library's own</b>: a song whose composer contribution (on
/// the recording or on its work) names the artist, on an album the artist is not
/// billed to. A cover that keeps the title and credits no composer is not found.
/// </remarks>
public static partial class SubsonicEndpoints
{
    private const int DefaultArtistCovers = 50;
    private const int LargestArtistCovers = 500;
    private static readonly TimeSpan MembershipLookupBudget = TimeSpan.FromSeconds(10);

    private static async Task<IResult> GetArtistRelations(
        HttpContext http,
        FonotecaDbContext db,
        IMusicBrainzCatalogue musicBrainz,
        IClock clock,
        CancellationToken cancellationToken)
    {
        if (SubsonicIds.AsArtist(Text(http, "id")) is not { } artistId) return SubsonicResult.Error(70, "No such artist.");

        var artist = await db.Artists.FirstOrDefaultAsync(row => row.Id == artistId, cancellationToken).ConfigureAwait(false);

        if (artist is null) return SubsonicResult.Error(70, "No such artist.");

        await EnsureMembershipsAsync(db, musicBrainz, clock, artist, cancellationToken).ConfigureAwait(false);

        var entries = ArtistMemberships.Read(artist.MembershipsJson);
        var inLibrary = await LibraryArtistsByMbidAsync(db, entries, cancellationToken).ConfigureAwait(false);
        var appearsOn = await AppearancesAsync(db, artistId, cancellationToken).ConfigureAwait(false);

        var groups = new List<(ArtistMemberships.Entry Entry, ArtistId? Id, IReadOnlyList<ReleaseGroupId> Albums)>();

        foreach (var entry in entries.Where(entry => entry.OtherIsGroup))
        {
            var id = inLibrary.TryGetValue(entry.Other, out var found) ? found : (ArtistId?)null;
            var albums = id is { } group
                ? await AlbumsWithAsync(db, group, artistId, appearsOn, cancellationToken).ConfigureAwait(false)
                : [];

            groups.Add((entry, id, albums));
        }

        var members = entries
            .Where(entry => !entry.OtherIsGroup)
            .Select(entry => (Entry: entry, Id: inLibrary.TryGetValue(entry.Other, out var found) ? found : (ArtistId?)null, Albums: (IReadOnlyList<ReleaseGroupId>)[]))
            .ToList();

        return SubsonicResult.Ok("artistRelations", result =>
        {
            result.Attr("artistId", SubsonicIds.Artist(artistId));
            result.Attr("type", ArtistMemberships.TypeOf(artist.Type));
            result.Children("members", members, WriteRelated);
            result.Children("groups", groups, WriteRelated);
        });
    }

    private static async Task<IResult> GetArtistCovers(
        HttpContext http,
        FonotecaDbContext db,
        CancellationToken cancellationToken)
    {
        if (SubsonicIds.AsArtist(Text(http, "id")) is not { } artistId) return SubsonicResult.Error(70, "No such artist.");

        var mbid = await db.Artists
            .AsNoTracking()
            .Where(row => row.Id == artistId)
            .Select(row => new { row.Mbid })
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        if (mbid is null) return SubsonicResult.Error(70, "No such artist.");

        var count = Math.Max(1, Number(http, "count", DefaultArtistCovers, LargestArtistCovers));
        var covers = mbid.Mbid is { } composer
            ? await CoversOfAsync(db, artistId, composer, count, cancellationToken).ConfigureAwait(false)
            : [];

        return SubsonicResult.Ok("artistCovers", result =>
            result.Children("album", covers, (writer, cover) =>
            {
                WriteAlbum(writer, cover.Album);
                writer.Strings("coveredSongIds", cover.Songs.Select(SubsonicIds.Song));
            }));
    }

    /// <summary>Asks MusicBrainz for the memberships unless an earlier answer is still believed, and stores what comes back.</summary>
    private static async Task EnsureMembershipsAsync(
        FonotecaDbContext db,
        IMusicBrainzCatalogue musicBrainz,
        IClock clock,
        Artist artist,
        CancellationToken cancellationToken)
    {
        if (artist.Mbid is not { } mbid) return;

        var foundAny = !string.IsNullOrEmpty(artist.MembershipsJson) && artist.MembershipsJson != "[]";

        if (ArtistMemberships.IsFresh(artist.MembershipsLookupUtc, foundAny, clock.UtcNow)) return;

        using var budget = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        budget.CancelAfter(MembershipLookupBudget);

        try
        {
            var described = await musicBrainz.GetArtistAsync(mbid, budget.Token).ConfigureAwait(false);

            artist.MembershipsJson = ArtistMemberships.Write(described?.Memberships ?? []);
            artist.MembershipsLookupUtc = clock.UtcNow;
            artist.Type ??= described?.Type;

            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception failure) when (
            failure is ProviderException
            || (failure is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            // Not stamped: the lookup did not happen, so the next open asks again.
            // The page gets what is stored, which for a first visit is nothing.
        }
    }

    private static async Task<Dictionary<Guid, ArtistId>> LibraryArtistsByMbidAsync(
        FonotecaDbContext db,
        IReadOnlyList<ArtistMemberships.Entry> entries,
        CancellationToken cancellationToken)
    {
        var mbids = entries.Select(entry => new Mbid(entry.Other)).Distinct().ToList();

        if (mbids.Count == 0) return [];

        var rows = await db.Artists
            .AsNoTracking()
            .Where(row => row.Mbid != null && mbids.Contains(row.Mbid.Value))
            .Select(row => new { row.Id, row.Mbid })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return rows.ToDictionary(row => row.Mbid!.Value.Value, row => row.Id);
    }

    /// <summary>The group's albums in the library the artist is credited on, as an album artist or on a song.</summary>
    private static async Task<IReadOnlyList<ReleaseGroupId>> AlbumsWithAsync(
        FonotecaDbContext db,
        ArtistId group,
        ArtistId member,
        HashSet<ReleaseGroupId> memberAppearsOn,
        CancellationToken cancellationToken) =>
        [.. (await AlbumsAsync(db, group, cancellationToken).ConfigureAwait(false))
            .Where(album => album.Artists.Any(billed => billed.Id == group)
                && (album.Artists.Any(billed => billed.Id == member) || memberAppearsOn.Contains(album.Id)))
            .OrderBy(album => album.Year ?? int.MaxValue)
            .Select(album => album.Id)];

    private static void WriteRelated(
        ISubsonicWriter writer,
        (ArtistMemberships.Entry Entry, ArtistId? Id, IReadOnlyList<ReleaseGroupId> Albums) related)
    {
        writer.Attr("id", related.Id is { } id ? SubsonicIds.Artist(id) : null);
        writer.Attr("name", related.Entry.Name);
        writer.Attr("musicBrainzId", related.Entry.Other.ToString());
        writer.Attr("begin", related.Entry.BeganYear);
        writer.Attr("end", related.Entry.EndedYear);
        writer.Strings("roles", related.Entry.Roles);
        writer.Strings("albumIds", related.Albums.Select(SubsonicIds.Album));
    }

    /// <summary>Albums by others holding a song the artist composed, the one with most such songs first.</summary>
    private static async Task<IReadOnlyList<(Album Album, IReadOnlyList<MediaFileId> Songs)>> CoversOfAsync(
        FonotecaDbContext db,
        ArtistId artist,
        Mbid composer,
        int count,
        CancellationToken cancellationToken)
    {
        var composedRecordings = db.Contributions
            .Where(contribution => contribution.Type == "composer" && contribution.ArtistMbid == composer && contribution.RecordingId != null)
            .Select(contribution => contribution.RecordingId);

        var composedWorks = db.Contributions
            .Where(contribution => contribution.Type == "composer" && contribution.ArtistMbid == composer && contribution.WorkId != null)
            .Select(contribution => contribution.WorkId);

        var songs = await db.MediaFiles
            .AsNoTracking()
            .Where(file => file.ReleaseGroupId != null
                && file.RecordingId != null
                && (composedRecordings.Contains(file.RecordingId)
                    || (file.Recording!.WorkId != null && composedWorks.Contains(file.Recording.WorkId))))
            .Select(file => new { file.Id, Album = file.ReleaseGroupId!.Value })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        if (songs.Count == 0) return [];

        var wanted = songs.Select(song => song.Album).ToHashSet();
        var albums = (await AlbumsAsync(db, artist: null, cancellationToken).ConfigureAwait(false))
            .Where(album => wanted.Contains(album.Id) && album.Artists.All(billed => billed.Id != artist))
            .ToDictionary(album => album.Id);

        return [.. songs
            .Where(song => albums.ContainsKey(song.Album))
            .GroupBy(song => song.Album)
            .Select(group => (Album: albums[group.Key], Songs: (IReadOnlyList<MediaFileId>)[.. group.Select(song => song.Id)]))
            .OrderByDescending(cover => cover.Songs.Count)
            .ThenBy(cover => cover.Album.Name, StringComparer.OrdinalIgnoreCase)
            .Take(count)];
    }
}
