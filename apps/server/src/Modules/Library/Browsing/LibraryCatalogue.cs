using Fonoteca.Library.Index;
using Microsoft.EntityFrameworkCore;

namespace Fonoteca.Library.Browsing;

internal sealed class LibraryCatalogue(IDbContextFactory<LibraryDbContext> database) : ILibraryCatalogue
{
    public async Task<IReadOnlyList<ArtistSummary>> GetArtistsAsync(MusicScope scope, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var billed = await context.Albums.Within(scope)
            .Select(album => album.ArtistIds)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var ids = billed.SelectMany(each => each).Distinct().ToArray();
        var artists = await context.Artists.AsNoTracking()
            .Where(artist => ids.Contains(artist.Id))
            .OrderBy(artist => artist.SortKey)
            .ThenBy(artist => artist.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var summaries = Queries.ToSummaries(artists, billed, scope);
        return scope.RootIds is null ? summaries : Queries.SortedAndMatched(summaries, null);
    }

    public async Task<ArtistDetails?> FindArtistAsync(
        string artistId,
        MusicScope scope,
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
            .Where(album => album.ArtistIds.Contains(artistId))
            .OrderBy(album => album.Year)
            .ThenBy(album => album.SortKey)
            .ThenBy(album => album.Id)
            .Select(album => album.Summary)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var summaries = await context.ToSummariesAsync([artist], scope, cancellationToken).ConfigureAwait(false);
        return new ArtistDetails(summaries[0], albums);
    }

    public async Task<AlbumDetails?> FindAlbumAsync(
        string albumId,
        MusicScope scope,
        CancellationToken cancellationToken)
    {
        albumId = Text.Askable(albumId);
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var album = await context.Albums.Within(scope)
            .AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == albumId, cancellationToken)
            .ConfigureAwait(false);
        if (album is null)
        {
            return null;
        }

        var songs = await context.Songs.AsNoTracking()
            .Where(song => song.AlbumId == albumId)
            .OrderBy(song => song.Disc)
            .ThenBy(song => song.Track)
            .ThenBy(song => song.Path)
            .Select(song => song.Song)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return new AlbumDetails(album.Summary, songs.DistinctBy(song => song.Id).ToList());
    }

    public async Task<Song?> FindSongAsync(string songId, MusicScope scope, CancellationToken cancellationToken)
    {
        songId = Text.Askable(songId);
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var row = await context.FirstCopies(scope)
            .AsNoTracking()
            .SingleOrDefaultAsync(song => song.SongId == songId, cancellationToken)
            .ConfigureAwait(false);
        return row?.Song;
    }

    public async Task<IReadOnlyList<GenreCount>> GetGenresAsync(MusicScope scope, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var songs = await context.Songs.Within(scope)
            .Where(song => song.Genres.Length > 0)
            .Select(song => new { song.SongId, song.AlbumId, song.Genres })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        // One genre however it is spelled, as the lists match it.
        return songs
            .SelectMany(song => song.Genres.Select(genre => (Genre: genre, song.SongId, song.AlbumId)))
            .GroupBy(entry => Text.Fold(entry.Genre))
            .OrderBy(genre => genre.Key, StringComparer.Ordinal)
            .Select(genre => new GenreCount(
                genre.CountBy(entry => entry.Genre).MaxBy(spelling => spelling.Value).Key,
                genre.Select(entry => entry.SongId).Distinct().Count(),
                genre.Select(entry => entry.AlbumId).OfType<string>().Distinct().Count()))
            .ToList();
    }
}
