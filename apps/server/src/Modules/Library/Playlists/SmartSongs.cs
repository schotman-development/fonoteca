using Fonoteca.Library.Browsing;
using Fonoteca.Library.Index;
using Microsoft.EntityFrameworkCore;

namespace Fonoteca.Library.Playlists;

/// <summary>A song and the copy of it a playlist names.</summary>
internal sealed record PlacedSong(SongPlace Place, Song Song);

/// <summary>
/// The songs smart rules choose. A song is in once, as its best copy (<see cref="CopyRank"/>), and a
/// random order is fixed by the rules' seed.
/// </summary>
internal sealed class SmartSongs(IDbContextFactory<LibraryDbContext> database, TimeProvider time)
{
    private sealed record Candidate(
        string Key,
        string SongId,
        int RootId,
        string Path,
        string TitleKey,
        string ArtistKey,
        string? AlbumId,
        int Disc,
        int Track,
        int? Year,
        DateTimeOffset Added,
        int? BitDepth,
        int? SamplingRate,
        int? BitRateKbps) : ICopy;

    public async Task<IReadOnlyList<PlacedSong>> FindAsync(SmartRules rules, MusicScope scope, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var predicate = SmartPredicates.Of(rules.Where, context, time.GetUtcNow());
        var candidates = await context.Songs.Within(scope).AsNoTracking()
            .Where(predicate)
            .Select(song => new Candidate(
                song.Key, song.SongId, song.RootId, song.Path, song.TitleKey, song.ArtistKey, song.AlbumId,
                song.Disc, song.Track, song.Year, song.Added, song.BitDepth, song.SamplingRate, song.BitRateKbps))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var chosen = candidates.GroupBy(candidate => candidate.SongId).Select(BestCopy).ToList();
        var albumKeys = rules.Order == SmartOrders.Album
            ? await AlbumSortKeysAsync(context, chosen, cancellationToken).ConfigureAwait(false)
            : [];
        var ordered = Ordered(chosen, rules, albumKeys).Take(rules.Limit ?? int.MaxValue).ToList();

        var keys = ordered.Select(candidate => candidate.Key).ToArray();
        var songs = await context.Songs.AsNoTracking()
            .Where(song => keys.Contains(song.Key))
            .Select(song => new { song.Key, song.Song })
            .ToDictionaryAsync(song => song.Key, song => song.Song, cancellationToken)
            .ConfigureAwait(false);
        return [.. ordered.Select(candidate => new PlacedSong(new SongPlace(candidate.RootId, candidate.Path), songs[candidate.Key]))];
    }

    private static Candidate BestCopy(IGrouping<string, Candidate> copies) => CopyRank.Best(copies);

    private static async Task<Dictionary<string, string>> AlbumSortKeysAsync(
        LibraryDbContext context,
        List<Candidate> chosen,
        CancellationToken cancellationToken)
    {
        var ids = chosen.Select(candidate => candidate.AlbumId).OfType<string>().Distinct().ToArray();
        return await context.Albums.AsNoTracking()
            .Where(album => ids.Contains(album.Id))
            .ToDictionaryAsync(album => album.Id, album => album.SortKey, cancellationToken)
            .ConfigureAwait(false);
    }

    private static IEnumerable<Candidate> Ordered(List<Candidate> songs, SmartRules rules, Dictionary<string, string> albumKeys)
    {
        var byId = StringComparer.Ordinal;
        return rules.Order switch
        {
            SmartOrders.Random => songs.OrderBy(song => Text.Hash(rules.Seed.ToString(System.Globalization.CultureInfo.InvariantCulture), song.SongId), byId),
            SmartOrders.Artist => songs.OrderBy(song => song.ArtistKey, byId).ThenBy(song => song.TitleKey, byId).ThenBy(song => song.SongId, byId),
            SmartOrders.Album => songs
                .OrderBy(song => song.AlbumId is { } id ? albumKeys.GetValueOrDefault(id, "") : "￿", byId)
                .ThenBy(song => song.Disc).ThenBy(song => song.Track).ThenBy(song => song.SongId, byId),
            SmartOrders.Year => songs.OrderBy(song => song.Year ?? int.MaxValue).ThenBy(song => song.TitleKey, byId).ThenBy(song => song.SongId, byId),
            SmartOrders.Newest => songs.OrderByDescending(song => song.Added).ThenBy(song => song.SongId, byId),
            SmartOrders.Oldest => songs.OrderBy(song => song.Added).ThenBy(song => song.SongId, byId),
            _ => songs.OrderBy(song => song.TitleKey, byId).ThenBy(song => song.ArtistKey, byId).ThenBy(song => song.SongId, byId),
        };
    }
}
