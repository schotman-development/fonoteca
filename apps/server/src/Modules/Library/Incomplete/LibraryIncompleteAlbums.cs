using Fonoteca.Library.Index;
using Fonoteca.Library.Needs;
using Fonoteca.Sdk.MusicBrainz;
using Microsoft.EntityFrameworkCore;

namespace Fonoteca.Library.Incomplete;

/// <summary>
/// ponytail: every album that names a release is judged at each read; MusicBrainz's answers are kept by
/// Insights so only the first read is slow (a second a release), and the count the sidebar polls reads them
/// from there. Keep the verdicts here if that stops being cheap.
/// </summary>
internal sealed class LibraryIncompleteAlbums(IDbContextFactory<LibraryDbContext> database, IMusicBrainz musicBrainz)
    : IIncompleteAlbums
{
    private const string Accepted = "accepted";

    public async Task<IReadOnlyList<IncompleteQuestion>> ListAsync(CancellationToken cancellationToken) =>
        Queue.Sorted((await OpenAsync(cancellationToken).ConfigureAwait(false)).Select(open => open.Question));

    public async Task<QueuePlace<IncompleteQuestion>?> FindAsync(string id, CancellationToken cancellationToken) =>
        Queue.Place(await ListAsync(cancellationToken).ConfigureAwait(false), id);

    public async Task<Answered?> AcceptAsync(string id, CancellationToken cancellationToken)
    {
        var open = await OpenAsync(cancellationToken).ConfigureAwait(false);
        var sorted = Queue.Sorted(open.Select(each => each.Question));
        var index = sorted.FindIndex(question => question.Id == id);
        if (index < 0)
        {
            return null;
        }

        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await context.KeepAsync(Decisions.Incomplete, id, Accepted, open.Single(each => each.Question.Id == id).Shortfall.Basis, cancellationToken)
            .ConfigureAwait(false);
        return new Answered(Queue.NextOf(sorted, index));
    }

    private async Task<List<(IncompleteQuestion Question, Shortfall Shortfall)>> OpenAsync(CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var albums = await context.Albums.AsNoTracking()
            .Where(album => album.MusicBrainzId != null)
            .Select(album => new { album.Id, album.MusicBrainzId, album.Summary.Name, album.Summary.Artist })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var ids = albums.Select(album => album.Id).ToArray();
        var places = (await context.Songs.AsNoTracking()
                .Where(song => ids.Contains(song.AlbumId!))
                .Select(song => new { song.AlbumId, song.Disc, song.Track })
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false))
            .ToLookup(song => song.AlbumId!, song => (song.Disc, song.Track));
        var decided = await context.ReadAsync(Decisions.Incomplete, cancellationToken).ConfigureAwait(false);

        var open = new List<(IncompleteQuestion, Shortfall)>();
        foreach (var album in albums)
        {
            var release = await FindReleaseAsync(album.MusicBrainzId!, cancellationToken).ConfigureAwait(false);
            var shortfall = release is null ? null : IncompleteRule.Judge(release.Media, [.. places[album.Id]]);
            if (shortfall is null || (decided.TryGetValue(album.Id, out var answer) && answer.Basis == shortfall.Basis))
            {
                continue;
            }

            open.Add((new IncompleteQuestion(album.Id, album.Name, album.Artist, shortfall.Held, shortfall.Expected, shortfall.Missing), shortfall));
        }

        return open;
    }

    private async Task<MusicBrainzRelease?> FindReleaseAsync(string releaseId, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(releaseId, out var id))
        {
            return null;
        }

        try
        {
            return await musicBrainz.FindReleaseAsync(id, cancellationToken).ConfigureAwait(false);
        }
        catch (MusicBrainzUnavailableException)
        {
            return null;
        }
    }
}
