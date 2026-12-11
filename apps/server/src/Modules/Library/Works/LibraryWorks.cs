using Fonoteca.Library.Browsing;
using Fonoteca.Library.Catalogue;
using Fonoteca.Library.Index;
using Fonoteca.Library.Quality;
using Microsoft.EntityFrameworkCore;

namespace Fonoteca.Library.Works;

internal sealed class LibraryWorks(IDbContextFactory<LibraryDbContext> database) : ILibraryWorks
{
    public async Task<Page<WorkListEntry>> GetListAsync(WorkListQuery query, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var words = Text.Words(query.Text).Distinct().ToList();
        var matching = (await context.ListAsync(query.Scope, cancellationToken).ConfigureAwait(false))
            .Where(work => words.All(Text.Fold($"{work.Name} {string.Join(' ', work.Composers)} {string.Join(' ', work.Lyricists)}").Contains))
            .ToList();
        var sorted = query.Sort == WorkSort.MostRecordings
            ? matching.OrderByDescending(work => work.SongIds.Count).ThenBy(Title, StringComparer.Ordinal).ThenBy(work => work.Id, StringComparer.Ordinal)
            : matching.OrderBy(Title, StringComparer.Ordinal).ThenBy(work => work.Id, StringComparer.Ordinal);
        var page = sorted.Skip(Math.Max(query.Offset, 0)).Take(Paging.ClampCount(query.Count)).ToList();
        return new Page<WorkListEntry>(await context.EntriesAsync(page, query.Scope, cancellationToken).ConfigureAwait(false), matching.Count);
    }

    public async Task<WorkRecord?> FindAsync(string workId, MusicScope scope, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var work = (await context.ListAsync(scope, cancellationToken).ConfigureAwait(false)).SingleOrDefault(each => each.Id == workId);
        if (work is null)
        {
            return null;
        }

        var entry = (await context.EntriesAsync([work], scope, cancellationToken).ConfigureAwait(false))[0];
        var songIds = work.SongIds.ToArray();
        var songs = await context.FirstCopies(scope).AsNoTracking()
            .Where(song => songIds.Contains(song.SongId))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var albumIds = work.AlbumIds.ToArray();
        var albums = await context.Albums.Within(scope).AsNoTracking()
            .Where(album => albumIds.Contains(album.Id))
            .ToDictionaryAsync(album => album.Id, cancellationToken)
            .ConfigureAwait(false);
        var recordings = songs
            .Select(song => Recording(song, song.AlbumId is { } id ? albums.GetValueOrDefault(id) : null))
            .OrderBy(recording => recording.Year is null)
            .ThenBy(recording => recording.Year)
            .ThenBy(recording => Text.Fold(recording.Album ?? ""), StringComparer.Ordinal)
            .ThenBy(recording => recording.SongId, StringComparer.Ordinal)
            .ToList();
        var credits = work.Composers.Select(name => new WorkCredit("Composer", name))
            .Concat(work.Lyricists.Select(name => new WorkCredit("Lyricist", name)))
            .ToList();
        return new WorkRecord(entry, credits, recordings);
    }

    private static string Title(TaggedWork work) => Text.Fold(work.Name);

    private static WorkRecording Recording(SongRow row, AlbumRow? album) =>
        new()
        {
            SongId = row.SongId,
            Title = row.Song.Title,
            Performer = row.Song.Artist,
            PerformerId = row.Song.ArtistId,
            AlbumId = album?.Id,
            Album = album?.Summary.Name,
            Edition = album?.Summary.Version,
            Year = row.Song.Year,
            Duration = row.Song.Duration,
            Format = FileFormat.Text(row.Codec, row.BitDepth, row.SamplingRate, row.BitRateKbps),
            HasCover = row.Song.HasCover,
        };
}
