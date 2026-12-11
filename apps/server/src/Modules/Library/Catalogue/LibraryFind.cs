using Fonoteca.Library.Browsing;
using Fonoteca.Library.Index;
using Fonoteca.Library.Lists;
using Fonoteca.Library.Quality;
using Fonoteca.Library.Search;
using Microsoft.EntityFrameworkCore;

namespace Fonoteca.Library.Catalogue;

internal sealed class LibraryFind(
    ILibrarySearch search,
    ILibraryLists lists,
    IDbContextFactory<LibraryDbContext> database) : ILibraryFind
{
    public async Task<IReadOnlyList<SearchHit>> SearchAsync(FindQuery query, CancellationToken cancellationToken)
    {
        var offset = Math.Max(query.Offset, 0);
        var wanted = offset + Paging.ClampCount(query.Count);
        var kinds = query.Kinds is { Count: > 0 } asked ? asked : Enum.GetValues<SearchKind>();
        var hits = new List<SearchHit>();
        foreach (var kind in kinds.Distinct())
        {
            hits.AddRange(await FindAsync(kind, query, wanted, cancellationToken).ConfigureAwait(false));
        }

        // A stable sort: within a rank and a kind, each kind's own order stands.
        return [.. hits
            .OrderBy(hit => SearchRank.Of(hit.Title, query.Text))
            .ThenBy(hit => hit.Kind)
            .Skip(offset)
            .Take(Paging.ClampCount(query.Count))];
    }

    private async Task<IEnumerable<SearchHit>> FindAsync(SearchKind kind, FindQuery query, int count, CancellationToken cancellationToken)
    {
        var page = new SearchQuery(query.Text, 0, count, query.Scope);
        switch (kind)
        {
            case SearchKind.Artist:
                return (await search.SearchArtistsAsync(page, cancellationToken).ConfigureAwait(false))
                    .Select(artist => new SearchHit
                    {
                        Kind = kind,
                        Id = artist.Id,
                        Title = artist.Name,
                        MusicBrainzId = artist.MusicBrainzId,
                        HasCover = artist.HasCover,
                        Count = artist.AlbumCount,
                    });
            case SearchKind.Album:
                return (await lists.GetAlbumsAsync(
                        new AlbumQuery(new AlbumSelection.Matching(query.Text), query.Scope) { Count = count },
                        cancellationToken).ConfigureAwait(false))
                    .Select(album => new SearchHit
                    {
                        Kind = kind,
                        Id = album.Id,
                        Title = album.Name,
                        Artist = album.Artist,
                        ArtistId = album.ArtistId,
                        Year = album.Year,
                        ReleaseTypes = album.ReleaseTypes,
                        MusicBrainzId = album.MusicBrainzId,
                        HasCover = album.HasCover,
                        Count = album.SongCount,
                    });
            case SearchKind.Song:
                return (await search.SearchSongsAsync(page, cancellationToken).ConfigureAwait(false))
                    .Select(song => new SearchHit
                    {
                        Kind = kind,
                        Id = song.Id,
                        Title = song.Title,
                        Artist = song.Artist,
                        ArtistId = song.ArtistId,
                        Album = song.Album,
                        AlbumId = song.AlbumId,
                        Year = song.Year,
                        MusicBrainzId = song.MusicBrainzId,
                        HasCover = song.HasCover,
                    });
            default:
                return await WorksAsync(query, count, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<IEnumerable<SearchHit>> WorksAsync(FindQuery query, int count, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var works = await context.NamedWorksAsync(query.Scope, cancellationToken).ConfigureAwait(false);
        var words = Text.Words(query.Text).Distinct().ToList();
        return works
            .Where(work => words.All(Text.Fold($"{work.Name} {work.Composer}").Contains))
            .OrderBy(work => Text.Fold(work.Name), StringComparer.Ordinal)
            .ThenBy(work => work.Key, StringComparer.Ordinal)
            .Take(count)
            .Select(work => new SearchHit
            {
                Kind = SearchKind.Work,
                Title = work.Name,
                Artist = work.Composer,
                MusicBrainzId = work.MusicBrainzId,
                Count = work.Songs,
            });
    }
}
