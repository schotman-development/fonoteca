using Fonoteca.Library.Index;
using Fonoteca.Library.Quality;
using Microsoft.EntityFrameworkCore;

namespace Fonoteca.Library.Catalogue;

internal sealed class LibrarySongs(IDbContextFactory<LibraryDbContext> database) : ILibrarySongs
{
    public async Task<Page<SongListEntry>> GetListAsync(SongListQuery query, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var songs = context.FirstCopies(query.Scope).AsNoTracking().Matching(query.Text, song => song.SearchText);
        var total = await songs.CountAsync(cancellationToken).ConfigureAwait(false);
        var page = await Sorted(songs, query.Sort)
            .Skip(Math.Max(query.Offset, 0))
            .Take(Paging.ClampCount(query.Count))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return new Page<SongListEntry>([.. page.Select(ToEntry)], total);
    }

    private static IQueryable<SongRow> Sorted(IQueryable<SongRow> songs, SongSort sort) =>
        sort switch
        {
            SongSort.Title => songs.OrderBy(song => song.TitleKey).ThenBy(song => song.SongId),
            SongSort.RecentlyAdded => songs.OrderByDescending(song => song.Added).ThenBy(song => song.SongId),
            _ => songs.InLibraryOrder(),
        };

    private static SongListEntry ToEntry(SongRow row) =>
        new()
        {
            Id = row.SongId,
            Title = row.Song.Title,
            Artist = row.Song.Artist,
            ArtistId = row.Song.ArtistId,
            AlbumId = row.Song.AlbumId,
            Album = row.Song.Album,
            Year = row.Song.Year,
            Disc = row.Song.Disc,
            Track = row.Song.Track,
            Duration = row.Song.Duration,
            Format = FileFormat.Text(row.Codec, row.BitDepth, row.SamplingRate, row.BitRateKbps),
            Size = row.Size,
            Added = row.Added,
            HasCover = row.Song.HasCover,
        };
}
