using Fonoteca.Library.Browsing;
using Fonoteca.Library.Catalogue;
using Fonoteca.Library.Index;
using Fonoteca.Library.Quality;
using Microsoft.EntityFrameworkCore;

namespace Fonoteca.Library.Statistics;

/// <summary>Home's figures, each a query that reads no song whole and none that reads one song at a time.</summary>
internal sealed class LibraryStatistics(IDbContextFactory<LibraryDbContext> database) : ILibraryStatistics
{
    public async Task<LibraryFigures> GetAsync(MusicScope scope, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var albums = context.Albums.Within(scope);
        var songs = context.Songs.Within(scope);
        var billed = await albums.Select(album => album.ArtistIds).ToListAsync(cancellationToken).ConfigureAwait(false);
        var formats = await songs.Where(song => song.AlbumId != null).FormatsAsync(cancellationToken).ConfigureAwait(false);
        var albumCount = await albums.CountAsync(cancellationToken).ConfigureAwait(false);
        return new LibraryFigures(
            AlbumArtists: billed.SelectMany(each => each).Distinct().Count(),
            Albums: albumCount,
            Songs: await songs.Select(song => song.SongId).Distinct().CountAsync(cancellationToken).ConfigureAwait(false),
            Works: (await context.NamedWorksAsync(scope, cancellationToken).ConfigureAwait(false)).Count,
            Composers: await CountComposersAsync(context, scope, cancellationToken).ConfigureAwait(false),
            Bytes: await songs.SumAsync(song => song.Size, cancellationToken).ConfigureAwait(false),
            UntaggedFolders: await context.Folders.Within(scope)
                .CountAsync(folder => context.Songs.Any(song => song.FolderId == folder.Id && song.AlbumId == null), cancellationToken)
                .ConfigureAwait(false),
            Quality: new QualitySplit(
                HiRes: formats.Count(album => album.Value.Quality == QualityClass.HiRes),
                CdQuality: formats.Count(album => album.Value.Quality == QualityClass.CdQuality),
                Lossy: formats.Count(album => album.Value.Quality == QualityClass.Lossy)),
            Health: new LibraryHealth(
                MusicBrainz: new HealthCount(await albums.CountAsync(album => album.MusicBrainzId != null, cancellationToken).ConfigureAwait(false), albumCount),
                TagsComplete: new HealthCount(await albums.CountAsync(album => album.GenreKeys.Length > 0 && album.HasLabel, cancellationToken).ConfigureAwait(false), albumCount),
                Cover: new HealthCount(await albums.CountAsync(album => album.CoverPath != null || album.PicturePath != null, cancellationToken).ConfigureAwait(false), albumCount)));
    }

    /// <summary>A composer is a name, in lower case, that a song's composer tag states.</summary>
    private static async Task<int> CountComposersAsync(LibraryDbContext context, MusicScope scope, CancellationToken cancellationToken)
    {
        var roots = RootFilter.Of(scope);
        return await context.Database.SqlQuery<int>($"""
            select count(distinct lower(c))::integer as "Value"
            from library."Songs" s
            cross join lateral jsonb_array_elements_text(
                case when jsonb_typeof(s."Facts" -> 'Composers') = 'array' then s."Facts" -> 'Composers' else '[]'::jsonb end) c
            where ({roots.All} or s."RootId" = any({roots.Ids})) and c <> ''
            """).SingleAsync(cancellationToken).ConfigureAwait(false);
    }
}
