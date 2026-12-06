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
}
