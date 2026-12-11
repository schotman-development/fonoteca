using Fonoteca.Library.Browsing;
using Fonoteca.Library.Index;
using Fonoteca.Library.Quality;
using Microsoft.EntityFrameworkCore;

namespace Fonoteca.Library.Catalogue;

internal sealed partial class LibraryAlbums
{
    public async Task<AlbumRecord?> FindAsync(string albumId, MusicScope scope, CancellationToken cancellationToken)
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

        var rows = (await context.Songs.AsNoTracking()
            .Where(song => song.AlbumId == albumId)
            .OrderBy(song => song.Disc)
            .ThenBy(song => song.Track)
            .ThenBy(song => song.Path)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false)).DistinctBy(row => row.SongId).ToList();
        var folder = album.FolderId is null
            ? null
            : await context.Folders.AsNoTracking()
                .Where(row => row.Id == album.FolderId)
                .Select(row => row.Path)
                .SingleOrDefaultAsync(cancellationToken)
                .ConfigureAwait(false);
        var entry = (await context.OfAlbumsAsync([album], scope, cancellationToken).ConfigureAwait(false))[0];
        var summary = album.Summary;
        return new AlbumRecord(
            entry,
            summary,
            summary.Duration,
            [.. rows.Select(row => ToTrack(row, summary))],
            CreditGroups.Of([.. rows.Select(row => new CreditedSong(row.SongId, row.Song.Title, row.Song.Disc, row.Song.Track, row.Song.Credits))]),
            new AlbumTags
            {
                Title = summary.Name,
                AlbumArtist = summary.Artist,
                SortName = summary.SortName,
                Types = summary.ReleaseTypes,
                Released = summary.ReleaseDate ?? (summary.Year is { } year ? new PartialDate(year) : null),
                OriginalDate = summary.OriginalReleaseDate,
                Labels = summary.RecordLabels,
                Genres = summary.Genres,
                MusicBrainzReleaseId = summary.MusicBrainzId,
                Folder = folder,
            });
    }

    private static AlbumTrack ToTrack(SongRow row, AlbumSummary album)
    {
        var song = row.Song;
        var isOtherPerformer = song.Artist is not null && Text.Fold(song.Artist) != Text.Fold(album.Artist ?? "");
        return new AlbumTrack
        {
            Id = row.SongId,
            Title = song.Title,
            Disc = song.Disc,
            Track = song.Track,
            Artist = song.Artist,
            Performer = isOtherPerformer ? song.Artist : null,
            Duration = song.Duration,
            Format = FileFormat.Text(row.Codec, row.BitDepth, row.SamplingRate, row.BitRateKbps),
            Size = row.Size,
            FileName = Scan.LibraryPath.NameOf(row.Path),
            Path = row.Path,
            RecordingId = song.MusicBrainzId,
        };
    }
}
