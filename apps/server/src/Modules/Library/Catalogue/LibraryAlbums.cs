using Fonoteca.Library.Browsing;
using Fonoteca.Library.Index;
using Fonoteca.Library.Quality;
using Microsoft.EntityFrameworkCore;

namespace Fonoteca.Library.Catalogue;

internal sealed partial class LibraryAlbums(IDbContextFactory<LibraryDbContext> database) : ILibraryAlbums
{
    public async Task<Page<AlbumListEntry>> GetListAsync(AlbumListQuery query, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var keys = await ListedAsync(context, query, cancellationToken).ConfigureAwait(false);
        var total = await keys.CountAsync(cancellationToken).ConfigureAwait(false);
        var page = await Sorted(keys, query.Sort)
            .Skip(Math.Max(query.Offset, 0))
            .Take(Paging.ClampCount(query.Count))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var albumIds = page.Where(key => !key.IsFolder).Select(key => key.Id).ToArray();
        var folderIds = page.Where(key => key.IsFolder).Select(key => key.Id).ToArray();
        var albums = await context.Albums.AsNoTracking()
            .Where(album => albumIds.Contains(album.Id))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var folders = await context.Folders.AsNoTracking()
            .Where(folder => folderIds.Contains(folder.Id))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var entries = (await context.OfAlbumsAsync(albums, query.Scope, cancellationToken).ConfigureAwait(false))
            .Concat(await context.OfFoldersAsync(folders, query.Scope, cancellationToken).ConfigureAwait(false))
            .ToDictionary(entry => entry.Id);
        return new Page<AlbumListEntry>([.. page.Select(key => entries[key.Id])], total);
    }

    /// <summary>The albums and folders the query lists, as just what sorts them.</summary>
    private static async Task<IQueryable<ListKey>> ListedAsync(
        LibraryDbContext context,
        AlbumListQuery query,
        CancellationToken cancellationToken)
    {
        var folders = context.Folders.Within(query.Scope)
            .Where(folder => context.Songs.Any(song => song.FolderId == folder.Id && song.AlbumId == null))
            .Matching(query.Text, folder => folder.SortKey)
            .Select(folder => new ListKey
            {
                IsFolder = true,
                Id = folder.Id,
                SortKey = folder.SortKey,
                ArtistKey = "",
                Year = (int?)null,
                Added = folder.Added,
            });
        if (query.Status == AlbumStatus.Unidentified)
        {
            return folders;
        }

        var albums = (await WithStatusAndHealthAsync(context, context.Albums.Within(query.Scope), query, cancellationToken).ConfigureAwait(false))
            .Matching(query.Text, album => album.SearchText)
            .Select(album => new ListKey
            {
                IsFolder = false,
                Id = album.Id,
                SortKey = album.SortKey,
                ArtistKey = album.ArtistSortKey,
                Year = album.Year,
                Added = album.Added,
            });
        return query.Status is null && query.Health is null ? albums.Concat(folders) : albums;
    }

    private static async Task<IQueryable<AlbumRow>> WithStatusAndHealthAsync(
        LibraryDbContext context,
        IQueryable<AlbumRow> albums,
        AlbumListQuery query,
        CancellationToken cancellationToken)
    {
        albums = query.Health switch
        {
            AlbumHealth.NoMusicBrainz => albums.Where(album => album.MusicBrainzId == null),
            AlbumHealth.Incomplete => albums.Where(album => album.GenreKeys.Length == 0 || !album.HasLabel),
            AlbumHealth.NoCover => albums.Where(album => album.CoverPath == null && album.PicturePath == null),
            _ => albums,
        };
        switch (query.Status)
        {
            case AlbumStatus.Upgrade:
                var lossy = await LossyAlbumIdsAsync(context, query.Scope, cancellationToken).ConfigureAwait(false);
                return albums.Where(album => lossy.Contains(album.Id));
            case AlbumStatus.Duplicate:
                var duplicated = await DuplicatedTextsAsync(context, query.Scope, cancellationToken).ConfigureAwait(false);
                return albums.Where(album => duplicated.Contains(album.SearchText));
            default:
                return albums;
        }
    }

    /// <summary>Every album's format in one grouped query, and those whose worst file is lossy.</summary>
    internal static async Task<string[]> LossyAlbumIdsAsync(LibraryDbContext context, MusicScope scope, CancellationToken cancellationToken) =>
        [.. (await context.Songs.Within(scope).Where(song => song.AlbumId != null).FormatsAsync(cancellationToken).ConfigureAwait(false))
            .Where(album => album.Value.Quality == QualityClass.Lossy)
            .Select(album => album.Key)];

    private static async Task<string[]> DuplicatedTextsAsync(LibraryDbContext context, MusicScope scope, CancellationToken cancellationToken) =>
        await context.Albums.Within(scope)
            .GroupBy(album => album.SearchText)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key)
            .ToArrayAsync(cancellationToken)
            .ConfigureAwait(false);

    private static IOrderedQueryable<ListKey> Sorted(IQueryable<ListKey> keys, AlbumSort sort) =>
        sort switch
        {
            AlbumSort.Name => keys.OrderBy(key => key.SortKey).ThenBy(key => key.Id),
            AlbumSort.Artist => keys.OrderBy(key => key.ArtistKey).ThenBy(key => key.SortKey).ThenBy(key => key.Id),
            AlbumSort.Year => keys.OrderBy(key => key.Year == null).ThenByDescending(key => key.Year).ThenBy(key => key.Id),
            _ => keys.OrderByDescending(key => key.Added).ThenBy(key => key.Id),
        };

    private sealed class ListKey
    {
        public required bool IsFolder { get; init; }
        public required string Id { get; init; }
        public required string SortKey { get; init; }
        public required string ArtistKey { get; init; }
        public int? Year { get; init; }
        public required DateTimeOffset Added { get; init; }
    }
}
