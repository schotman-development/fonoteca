using Fonoteca.Library.Browsing;
using Fonoteca.Library.Catalogue;
using Fonoteca.Library.Index;
using Microsoft.EntityFrameworkCore;

namespace Fonoteca.Library.Works;

/// <summary>
/// The artists a song's composer tag names. A song names a composer by the name its tag states, so a composer
/// holds the songs whose tag, folded, spells the artist's name.
/// </summary>
internal sealed class LibraryComposers(IDbContextFactory<LibraryDbContext> database) : ILibraryComposers
{
    private const string ComposerRole = "composer";

    public async Task<Page<ComposerListEntry>> GetListAsync(ComposerListQuery query, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var billed = await context.Albums.Within(query.Scope).Select(album => album.ArtistIds).ToListAsync(cancellationToken).ConfigureAwait(false);
        var rows = await context.Artists.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false);
        var followed = query.FollowedNames.Select(Text.Fold).ToHashSet();
        var held = await HoldingsAsync(context, query.Scope, cancellationToken).ConfigureAwait(false);
        var composers = Queries.SortedAndMatched(Queries.ToSummaries(rows, billed, query.Scope), query.Text)
            .Where(artist => artist.Roles.Contains(ComposerRole) && held.Songs.ContainsKey(Text.Fold(artist.Name)))
            .Where(artist => query.Show != ComposerShow.Following || followed.Contains(Text.Fold(artist.Name)))
            .ToList();
        var entries = composers.Select(artist => Entry(artist, held)).ToList();
        var sorted = query.Sort == ComposerSort.MostAlbums ? [.. entries.OrderByDescending(entry => entry.AlbumCount)] : entries;
        return new Page<ComposerListEntry>([.. sorted.Skip(Math.Max(query.Offset, 0)).Take(Paging.ClampCount(query.Count))], sorted.Count);
    }

    public async Task<ComposerRecord?> FindAsync(string composerId, MusicScope scope, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var artist = await context.Artists.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == Text.Askable(composerId), cancellationToken)
            .ConfigureAwait(false);
        if (artist is null)
        {
            return null;
        }

        var summary = (await context.ToSummariesAsync([artist], scope, cancellationToken).ConfigureAwait(false))[0];
        var held = await HoldingsAsync(context, scope, cancellationToken).ConfigureAwait(false);
        if (!summary.Roles.Contains(ComposerRole) || !held.Songs.ContainsKey(Text.Fold(summary.Name)))
        {
            return null;
        }

        var songIds = held.Songs[Text.Fold(summary.Name)];
        var works = (await context.ListAsync(scope, cancellationToken).ConfigureAwait(false))
            .Where(work => work.SongIds.Overlaps(songIds))
            .OrderBy(work => Text.Fold(work.Name), StringComparer.Ordinal)
            .ThenBy(work => work.Id, StringComparer.Ordinal)
            .ToList();
        var albumIds = held.Albums[Text.Fold(summary.Name)].ToArray();
        var albums = await context.Albums.Within(scope).AsNoTracking()
            .Where(album => albumIds.Contains(album.Id))
            .OrderBy(album => album.Year == null)
            .ThenByDescending(album => album.Year)
            .ThenBy(album => album.SortKey)
            .ThenBy(album => album.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return new ComposerRecord(
            Entry(summary, held),
            await context.EntriesAsync(works, scope, cancellationToken).ConfigureAwait(false),
            await context.OfAlbumsAsync(albums, scope, cancellationToken).ConfigureAwait(false));
    }

    private static ComposerListEntry Entry(ArtistSummary artist, Holdings held)
    {
        var name = Text.Fold(artist.Name);
        return new ComposerListEntry(
            artist.Id,
            artist.Name,
            held.Songs.TryGetValue(name, out var songs) ? held.WorkCount(songs) : 0,
            held.Albums.TryGetValue(name, out var albums) ? albums.Count : 0,
            artist.HasCover);
    }

    /// <summary>The songs and albums each composer name holds, by folded name, and the works each song names.</summary>
    private static async Task<Holdings> HoldingsAsync(LibraryDbContext context, MusicScope scope, CancellationToken cancellationToken)
    {
        var roots = RootFilter.Of(scope);
        var rows = await context.Database.SqlQuery<ComposerSongRow>($"""
            select distinct c as "Name", s."SongId" as "SongId", s."AlbumId" as "AlbumId"
            from library."Songs" s
            cross join lateral jsonb_array_elements_text(
                case when jsonb_typeof(s."Facts" -> 'Composers') = 'array' then s."Facts" -> 'Composers' else '[]'::jsonb end) c
            where ({roots.All} or s."RootId" = any({roots.Ids})) and c <> ''
            """).ToListAsync(cancellationToken).ConfigureAwait(false);
        var worksOfSong = (await context.ListAsync(scope, cancellationToken).ConfigureAwait(false))
            .SelectMany(work => work.SongIds.Select(songId => (songId, work.Id)))
            .ToLookup(pair => pair.songId, pair => pair.Id);
        var byName = rows.GroupBy(row => Text.Fold(row.Name)).ToList();
        return new Holdings(
            byName.ToDictionary(group => group.Key, group => (IReadOnlySet<string>)group.Select(row => row.SongId).ToHashSet()),
            byName.ToDictionary(group => group.Key, group => (IReadOnlySet<string>)group.Select(row => row.AlbumId).OfType<string>().ToHashSet()),
            worksOfSong);
    }

    private sealed record Holdings(
        Dictionary<string, IReadOnlySet<string>> Songs,
        Dictionary<string, IReadOnlySet<string>> Albums,
        ILookup<string, string> WorksOfSong)
    {
        public int WorkCount(IEnumerable<string> songIds) => songIds.SelectMany(song => WorksOfSong[song]).Distinct().Count();
    }

    private sealed class ComposerSongRow
    {
        public string Name { get; set; } = "";
        public string SongId { get; set; } = "";
        public string? AlbumId { get; set; }
    }
}
