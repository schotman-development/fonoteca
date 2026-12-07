using Fonoteca.Library.Browsing;
using Fonoteca.Library.Index;
using Microsoft.EntityFrameworkCore;

namespace Fonoteca.Library.Lists;

internal sealed class LibraryLists(IDbContextFactory<LibraryDbContext> database) : ILibraryLists
{
    public async Task<IReadOnlyList<AlbumSummary>> GetAlbumsAsync(
        AlbumQuery query,
        CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var albums = context.Albums.Within(query.Scope).AsNoTracking();
        if (query.ForFolderViews)
        {
            albums = albums.Where(album => album.FolderId != null);
        }

        if (query.Selection is AlbumSelection.Among among)
        {
            return await FindAmongAsync(albums, among.Ids, query, cancellationToken).ConfigureAwait(false);
        }

        return await Select(albums, query.Selection)
            .Skip(query.Offset)
            .Take(query.Count)
            .Select(album => album.Summary)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<Song>> GetRandomSongsAsync(
        RandomSongQuery query,
        CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var songs = context.FirstCopies(query.Scope);
        if (query.Genre is not null)
        {
            var genre = Text.Fold(query.Genre);
            songs = songs.Where(song => song.GenreKeys.Contains(genre));
        }

        if (query.FromYear is { } from)
        {
            songs = songs.Where(song => song.Year >= from);
        }

        if (query.ToYear is { } to)
        {
            songs = songs.Where(song => song.Year <= to);
        }

        return await songs.OrderBy(_ => EF.Functions.Random())
            .Take(query.Count)
            .Select(song => song.Song)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<Song>> GetSongsByGenreAsync(
        GenreSongQuery query,
        CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var genre = Text.Fold(query.Genre);
        return await context.FirstCopies(query.Scope)
            .Where(song => song.GenreKeys.Contains(genre))
            .InLibraryOrder()
            .Skip(query.Offset)
            .Take(query.Count)
            .Select(song => song.Song)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<ArtistSummary>> FindArtistsAsync(
        IReadOnlyList<string> ids,
        MusicScope scope,
        CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var wanted = Text.Askable(ids);
        var visible = await context.FindVisibleArtistIdsAsync(scope, cancellationToken).ConfigureAwait(false);
        var rows = await context.Artists.AsNoTracking()
            .Where(artist => wanted.Contains(artist.Id))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var seen = rows.Where(artist => visible?.Contains(artist.Id) != false).ToList();
        var found = await context.ToSummariesAsync(seen, scope, cancellationToken).ConfigureAwait(false);
        return InOrderOf(ids, found.ToDictionary(artist => artist.Id));
    }

    public async Task<IReadOnlyList<Song>> FindSongsAsync(
        IReadOnlyList<string> ids,
        MusicScope scope,
        CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var wanted = Text.Askable(ids);
        var found = await context.FirstCopies(scope)
            .Where(song => wanted.Contains(song.SongId))
            .Select(song => song.Song)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return InOrderOf(ids, found.ToDictionary(song => song.Id));
    }

    public async Task<IReadOnlyList<string>> GetSongIdsByArtistAsync(
        string artistId,
        MusicScope scope,
        CancellationToken cancellationToken)
    {
        artistId = Text.Askable(artistId);
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        return await context.FirstCopies(scope)
            .Where(song => song.ArtistIds.Contains(artistId))
            .Select(song => song.SongId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<string>> GetSongIdsByArtistNameAsync(
        string artistName,
        MusicScope scope,
        CancellationToken cancellationToken)
    {
        var artistKey = Text.Fold(artistName);
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        return await context.FirstCopies(scope)
            .Where(song => song.ArtistKey == artistKey)
            .Select(song => song.SongId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<FoundFolder>> FindFoldersAsync(
        IReadOnlyList<string> ids,
        MusicScope scope,
        CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var wanted = Text.Askable(ids);
        var found = await context.Folders.Within(scope)
            .AsNoTracking()
            .Where(folder => wanted.Contains(folder.Id))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return InOrderOf(ids, found.ToDictionary(
            folder => folder.Id,
            folder => new FoundFolder(folder.ToFolder(), folder.IsAlbum)));
    }

    private static List<T> InOrderOf<T>(IReadOnlyList<string> ids, Dictionary<string, T> found)
        where T : class =>
        ids.Select(id => found.GetValueOrDefault(id)).OfType<T>().ToList();

    private static async Task<IReadOnlyList<AlbumSummary>> FindAmongAsync(
        IQueryable<AlbumRow> albums,
        IReadOnlyList<string> ids,
        AlbumQuery query,
        CancellationToken cancellationToken)
    {
        var wanted = Text.Askable(ids);
        var named = query.ForFolderViews
            ? albums.Where(album => wanted.Contains(album.Id) || wanted.Contains(album.FolderId!))
            : albums.Where(album => wanted.Contains(album.Id));
        var rows = await named.ToListAsync(cancellationToken).ConfigureAwait(false);

        var byName = rows.ToDictionary(row => row.Id);
        if (query.ForFolderViews)
        {
            foreach (var row in rows)
            {
                byName[row.FolderId!] = row;
            }
        }

        return InOrderOf(ids, byName)
            .Distinct()
            .Skip(query.Offset)
            .Take(query.Count)
            .Select(row => row.Summary)
            .ToList();
    }

    private static IQueryable<AlbumRow> Select(IQueryable<AlbumRow> albums, AlbumSelection selection)
    {
        switch (selection)
        {
            case AlbumSelection.AtRandom:
                return albums.OrderBy(_ => EF.Functions.Random());
            case AlbumSelection.NewestFirst:
                return albums.OrderByDescending(album => album.Added).ThenBy(album => album.Id);
            case AlbumSelection.ByName:
                return albums.OrderBy(album => album.SortKey).ThenBy(album => album.Id);
            case AlbumSelection.ByArtist:
                return albums.OrderBy(album => album.ArtistSortKey)
                    .ThenBy(album => album.SortKey)
                    .ThenBy(album => album.Id);
            case AlbumSelection.InYears years:
                var first = Math.Min(years.From, years.To);
                var last = Math.Max(years.From, years.To);
                var within = albums.Where(album => album.Year >= first && album.Year <= last);
                var byYear = years.From > years.To
                    ? within.OrderByDescending(album => album.Year)
                    : within.OrderBy(album => album.Year);
                return byYear.ThenBy(album => album.SortKey).ThenBy(album => album.Id);
            case AlbumSelection.InGenre genre:
                var key = Text.Fold(genre.Genre);
                return albums.Where(album => album.GenreKeys.Contains(key))
                    .OrderBy(album => album.SortKey)
                    .ThenBy(album => album.Id);
            case AlbumSelection.Matching matching:
                return albums.Matching(matching.Text, album => album.SearchText)
                    .OrderBy(album => album.SortKey)
                    .ThenBy(album => album.Id);
            default:
                throw new ArgumentOutOfRangeException(nameof(selection), selection, "Not a selection.");
        }
    }
}
