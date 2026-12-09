using Fonoteca.Library.Browsing;
using Fonoteca.Library.Index;
using Microsoft.EntityFrameworkCore;

namespace Fonoteca.Library.Search;

internal sealed class LibrarySearch(IDbContextFactory<LibraryDbContext> database) : ILibrarySearch
{
    public async Task<IReadOnlyList<ArtistSummary>> SearchArtistsAsync(
        SearchQuery query,
        CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        if (await context.FindVisibleArtistIdsAsync(query.Scope, cancellationToken).ConfigureAwait(false) is { } seen)
        {
            // What the reader may call an artist is in the rows, so the match is made on that, not in SQL.
            var ids = seen.ToArray();
            var visible = await context.Artists.AsNoTracking()
                .Where(artist => ids.Contains(artist.Id))
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            return Queries.SortedAndMatched(await context.ToSummariesAsync(visible, query.Scope, cancellationToken).ConfigureAwait(false), query.Text)
                .Skip(query.Offset)
                .Take(query.Count)
                .ToList();
        }

        var matching = context.Artists.AsNoTracking().Matching(query.Text, artist => artist.SearchText);

        var rows = await matching.OrderBy(artist => artist.SortKey)
            .ThenBy(artist => artist.Id)
            .Skip(query.Offset)
            .Take(query.Count)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return await context.ToSummariesAsync(rows, query.Scope, cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<Song>> SearchSongsAsync(SearchQuery query, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        return await context.FirstCopies(query.Scope)
            .Matching(query.Text, song => song.SearchText)
            .InLibraryOrder()
            .Skip(query.Offset)
            .Take(query.Count)
            .Select(song => song.Song)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<Folder>> SearchArtistFoldersAsync(
        SearchQuery query,
        CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var folders = await context.Folders.Within(query.Scope)
            .AsNoTracking()
            .Where(folder => !folder.IsAlbum)
            .Matching(query.Text, folder => folder.SortKey)
            .OrderBy(folder => folder.SortKey)
            .ThenBy(folder => folder.Id)
            .Skip(query.Offset)
            .Take(query.Count)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return folders.Select(folder => folder.ToFolder()).ToList();
    }
}
