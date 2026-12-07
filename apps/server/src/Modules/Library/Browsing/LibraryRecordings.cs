using Fonoteca.Library.Index;
using Microsoft.EntityFrameworkCore;

namespace Fonoteca.Library.Browsing;

internal sealed class LibraryRecordings(IDbContextFactory<LibraryDbContext> database) : ILibraryRecordings
{
    public async Task<IReadOnlyDictionary<string, RecordedSong>> FindSongsAsync(
        IReadOnlyList<string> recordingIds,
        CancellationToken cancellationToken)
    {
        var wanted = recordingIds.Select(id => id.ToLowerInvariant()).Distinct().ToArray();
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var found = await context.Songs
            .AsNoTracking()
            .Where(song => wanted.Contains(song.RecordingId!))
            .Select(song => new { Recording = song.RecordingId!, song.SongId, song.AlbumId, song.Added })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return found
            .GroupBy(song => song.Recording)
            .ToDictionary(
                recording => recording.Key,
                recording =>
                {
                    var first = recording.OrderBy(song => song.Added).ThenBy(song => song.SongId, StringComparer.Ordinal).First();
                    return new RecordedSong(first.SongId, first.AlbumId);
                });
    }

    public async Task<IReadOnlyDictionary<string, string>> FindArtistIdsAsync(
        IReadOnlyList<string> musicBrainzIds,
        CancellationToken cancellationToken)
    {
        var wanted = musicBrainzIds.Select(id => id.ToLowerInvariant()).Distinct().ToArray();
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var found = await context.Artists
            .AsNoTracking()
            .Where(artist => wanted.Contains(artist.MusicBrainzId!))
            .Select(artist => new { Musicbrainz = artist.MusicBrainzId!, artist.Id })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        // Two artists of one id are the scan's doing; the first by id keeps the answer the same each time.
        return found
            .GroupBy(artist => artist.Musicbrainz)
            .ToDictionary(group => group.Key, group => group.Min(artist => artist.Id)!);
    }
}
