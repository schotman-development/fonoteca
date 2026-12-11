using Fonoteca.Library.Browsing;
using Fonoteca.Library.Index;
using Microsoft.EntityFrameworkCore;

namespace Fonoteca.Library.Catalogue;

internal sealed class LibraryArtists(IDbContextFactory<LibraryDbContext> database) : ILibraryArtists
{
    private const int GenresShown = 3;

    public async Task<Page<ArtistListEntry>> GetListAsync(ArtistListQuery query, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var billed = await context.Albums.Within(query.Scope)
            .Select(album => album.ArtistIds)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var ids = query.Show == ArtistShow.AlbumArtists
            ? billed.SelectMany(each => each).Distinct().ToArray()
            : await NamedIdsAsync(context, query.Scope, cancellationToken).ConfigureAwait(false);
        var rows = await context.Artists.AsNoTracking()
            .Where(artist => ids.Contains(artist.Id))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        // Name, sort name and billing are what the caller's folders say, so the match is made on those.
        var followed = query.FollowedNames.Select(Text.Fold).ToHashSet();
        var matching = Queries.SortedAndMatched(Queries.ToSummaries(rows, billed, query.Scope), query.Text)
            .Where(artist => query.Show != ArtistShow.Following || followed.Contains(Text.Fold(artist.Name)))
            .ToList();
        var sorted = query.Sort == ArtistSort.MostAlbums ? matching.OrderByDescending(artist => artist.AlbumCount).ToList() : matching;
        var page = sorted.Skip(Math.Max(query.Offset, 0)).Take(Paging.ClampCount(query.Count)).ToList();
        var genres = await GenresOfAsync(context, page.Select(artist => artist.Id).ToArray(), query.Scope, cancellationToken).ConfigureAwait(false);
        return new Page<ArtistListEntry>(
            [.. page.Select(artist => new ArtistListEntry(
                artist,
                genres.GetValueOrDefault(artist.Id) ?? [],
                followed.Contains(Text.Fold(artist.Name))))],
            sorted.Count);
    }

    public async Task<ArtistRecord?> FindAsync(
        string artistId,
        MusicScope scope,
        IReadOnlyCollection<string> followedNames,
        CancellationToken cancellationToken)
    {
        artistId = Text.Askable(artistId);
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var artist = await context.Artists.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == artistId, cancellationToken)
            .ConfigureAwait(false);
        if (artist is null
            || !await context.Songs.Within(scope)
                .AnyAsync(song => song.ArtistIds.Contains(artistId), cancellationToken)
                .ConfigureAwait(false))
        {
            return null;
        }

        var albums = await context.Albums.Within(scope)
            .AsNoTracking()
            .Where(album => album.ArtistIds.Contains(artistId))
            .OrderBy(album => album.Year == null)
            .ThenByDescending(album => album.Year)
            .ThenBy(album => album.SortKey)
            .ThenBy(album => album.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var summary = (await context.ToSummariesAsync([artist], scope, cancellationToken).ConfigureAwait(false))[0];
        var genres = await GenresOfAsync(context, [artistId], scope, cancellationToken).ConfigureAwait(false);
        var isFollowed = followedNames.Select(Text.Fold).Contains(Text.Fold(summary.Name));
        return new ArtistRecord(
            new ArtistListEntry(summary, genres.GetValueOrDefault(artistId) ?? [], isFollowed),
            await context.OfAlbumsAsync(albums, scope, cancellationToken).ConfigureAwait(false));
    }

    /// <summary>Everybody a song in the scope names, in one query that reads no song.</summary>
    private static async Task<string[]> NamedIdsAsync(LibraryDbContext context, MusicScope scope, CancellationToken cancellationToken)
    {
        var roots = RootFilter.Of(scope);
        return await context.Database.SqlQuery<string>($"""
            select distinct a as "Value"
            from library."Songs" s, unnest(s."ArtistIds") a
            where ({roots.All} or s."RootId" = any({roots.Ids}))
            """).ToArrayAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// The genres on each artist's songs, most songs first and spelled as most of them spell it. A genre's
    /// key and its spelling are unnested together, so they stay a pair.
    /// </summary>
    private static async Task<Dictionary<string, IReadOnlyList<string>>> GenresOfAsync(
        LibraryDbContext context,
        string[] artistIds,
        MusicScope scope,
        CancellationToken cancellationToken)
    {
        if (artistIds.Length == 0)
        {
            return [];
        }

        var roots = RootFilter.Of(scope);
        var rows = await context.Database.SqlQuery<ArtistGenreRow>($"""
            select a as "ArtistId", g.key as "Key", g.name as "Name", count(distinct s."SongId")::integer as "Songs"
            from library."Songs" s, unnest(s."ArtistIds") a, unnest(s."GenreKeys", s."Genres") as g(key, name)
            where ({roots.All} or s."RootId" = any({roots.Ids})) and a = any({artistIds})
            group by a, g.key, g.name
            """).ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows
            .GroupBy(row => row.ArtistId)
            .ToDictionary(
                artist => artist.Key,
                artist => (IReadOnlyList<string>)[.. artist
                    .GroupBy(row => row.Key)
                    .Select(genre => (Name: genre.MaxBy(row => row.Songs)!.Name, Songs: genre.Sum(row => row.Songs), Key: genre.Key))
                    .OrderByDescending(genre => genre.Songs)
                    .ThenBy(genre => genre.Key, StringComparer.Ordinal)
                    .Take(GenresShown)
                    .Select(genre => genre.Name)]);
    }

    private sealed class ArtistGenreRow
    {
        public string ArtistId { get; set; } = "";
        public string Key { get; set; } = "";
        public string Name { get; set; } = "";
        public int Songs { get; set; }
    }
}
