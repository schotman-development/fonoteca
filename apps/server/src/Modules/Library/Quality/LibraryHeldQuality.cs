using Fonoteca.Library.Browsing;
using Fonoteca.Library.Index;
using Microsoft.EntityFrameworkCore;

namespace Fonoteca.Library.Quality;

internal sealed class LibraryHeldQuality(IDbContextFactory<LibraryDbContext> database) : ILibraryHeldQuality
{
    public async Task<IReadOnlyList<string>> GetAlbumIdsBelowHiResAsync(MusicScope scope, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var formats = await context.Songs.Within(scope)
            .Where(song => song.AlbumId != null)
            .FormatsAsync(cancellationToken)
            .ConfigureAwait(false);
        return [.. formats.Where(format => format.Value.Quality < QualityClass.HiRes).Select(format => format.Key).Order(StringComparer.Ordinal)];
    }

    public async Task<IReadOnlyList<HeldAlbumQuality>> FindAsync(
        IReadOnlyCollection<string> albumIds,
        MusicScope scope,
        CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var ids = albumIds.ToArray();
        var albums = await context.Albums.Within(scope).AsNoTracking()
            .Where(album => ids.Contains(album.Id))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var formats = await context.Songs.Within(scope)
            .Where(song => song.AlbumId != null && ids.Contains(song.AlbumId))
            .FormatsAsync(cancellationToken)
            .ConfigureAwait(false);
        return [.. albums
            .Where(album => formats.ContainsKey(album.Id))
            .Select(album => new HeldAlbumQuality(
                album.Id,
                album.Summary.Artist,
                album.Summary.Name,
                album.Year,
                formats[album.Id].Text,
                formats[album.Id].Quality,
                formats[album.Id].Files))];
    }

    public async Task<IReadOnlyList<HeldSong>> GetSongsAsync(string albumId, MusicScope scope, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var rows = await context.Songs.Within(scope).AsNoTracking()
            .Where(song => song.AlbumId == albumId)
            .OrderBy(song => song.Disc)
            .ThenBy(song => song.Track)
            .ThenBy(song => song.Path)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return [.. rows.Select(row => new HeldSong(
            row.SongId,
            row.Song.Title,
            row.Disc > 0 ? row.Disc : null,
            row.Track > 0 ? row.Track : null,
            row.RootId,
            row.Path))];
    }

    public async Task<string?> FindAlbumIdInFolderAsync(int rootId, string folder, MusicScope scope, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var prefix = folder.Replace('\\', '/').TrimEnd('/') + "/";
        return await context.Songs.Within(scope)
            .Where(song => song.RootId == rootId && song.AlbumId != null && song.Path.StartsWith(prefix))
            .OrderBy(song => song.Path)
            .Select(song => song.AlbumId)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
    }
}
