using Fonoteca.Library.Browsing;
using Fonoteca.Library.Index;
using Microsoft.EntityFrameworkCore;

namespace Fonoteca.Library.Similarity;

internal sealed class LibraryAudio(IDbContextFactory<LibraryDbContext> database, LibraryOptions options) : ILibraryAudio
{
    public async Task<IReadOnlyList<SongFile>> GetSongFilesAsync(
        string? afterSongId,
        int count,
        CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var songs = context.Songs.AsNoTracking();
        if (afterSongId is not null)
        {
            songs = songs.Where(song => song.SongId.CompareTo(afterSongId) > 0);
        }

        var ids = await songs.Select(song => song.SongId).Distinct()
            .OrderBy(id => id).Take(count)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var copies = await context.Songs.AsNoTracking()
            .Where(song => ids.Contains(song.SongId))
            .Select(song => new { song.SongId, song.RootId, song.Path })
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        // The copy first by root and path, as everywhere the library picks one.
        return ids
            .Select(id => copies.Where(copy => copy.SongId == id)
                .OrderBy(copy => copy.RootId).ThenBy(copy => copy.Path, StringComparer.Ordinal).First())
            .Select(copy => (copy.SongId, Root: options.Roots.FirstOrDefault(root => root.Id == copy.RootId), copy.Path))
            .Where(copy => copy.Root is not null)
            .Select(copy => new SongFile(copy.SongId, System.IO.Path.GetFullPath(System.IO.Path.Combine(copy.Root!.Path, copy.Path))))
            .ToList();
    }

    public async Task<IReadOnlySet<string>> GetSongIdsAsync(MusicScope scope, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var ids = await context.Songs.AsNoTracking().Within(scope)
            .Select(song => song.SongId).Distinct()
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return ids.ToHashSet(StringComparer.Ordinal);
    }
}
