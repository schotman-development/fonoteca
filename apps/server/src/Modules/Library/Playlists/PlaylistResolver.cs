using Fonoteca.Library.Browsing;
using Fonoteca.Library.Index;
using Microsoft.EntityFrameworkCore;

namespace Fonoteca.Library.Playlists;

/// <summary>
/// Playlist files read against the index: which line names a song the library holds. One query looks up
/// every path of every playlist, never a song at a time.
/// </summary>
internal sealed class PlaylistResolver(
    IDbContextFactory<LibraryDbContext> database,
    PlaylistPlaces places,
    SmartSongs smartSongs)
{
    private const string MissingPrefix = "missing:";
    private const int MostCovers = 4;

    private sealed record Held(string SongId, Song Song);

    public async Task<IReadOnlyList<PlaylistRecord>> ResolveAsync(
        IReadOnlyList<StoredPlaylist> playlists,
        MusicScope scope,
        CancellationToken cancellationToken)
    {
        var held = await FindHeldAsync(playlists, scope, cancellationToken).ConfigureAwait(false);
        var records = new List<PlaylistRecord>();
        foreach (var playlist in playlists)
        {
            records.Add(await RecordAsync(playlist, held, scope, cancellationToken).ConfigureAwait(false));
        }

        return records;
    }

    public static string KeyOfMissing(string location) => MissingPrefix + location;

    private async Task<PlaylistRecord> RecordAsync(
        StoredPlaylist playlist,
        Dictionary<SongPlace, Held> held,
        MusicScope scope,
        CancellationToken cancellationToken)
    {
        var rules = playlist.Document.SmartRules is { } json ? SmartRules.FromJson(json) : null;
        var lines = playlist.Document.SmartRules is null
            ? playlist.Document.Entries.Select(entry => LineOf(entry, held)).ToList()
            : await SmartLinesAsync(rules, scope, cancellationToken).ConfigureAwait(false);
        return new PlaylistRecord(Summarise(playlist, lines, rules is not null), lines, rules, playlist.IsWritable);
    }

    private PlaylistLine LineOf(PlaylistEntry entry, Dictionary<SongPlace, Held> held)
    {
        var found = places.Resolve(entry.Location) is { } place && held.TryGetValue(place, out var song) ? song : null;
        return found is null
            ? new PlaylistLine(KeyOfMissing(entry.Location), entry.Location, entry.Title, entry.Artist, entry.Seconds, null)
            : new PlaylistLine(found.SongId, entry.Location, found.Song.Title, found.Song.Artist, Seconds(found.Song), found.Song);
    }

    private async Task<List<PlaylistLine>> SmartLinesAsync(SmartRules? rules, MusicScope scope, CancellationToken cancellationToken)
    {
        if (rules is null || SmartRulesCheck.Problem(rules) is not null)
        {
            return [];
        }

        var songs = await smartSongs.FindAsync(rules, scope, cancellationToken).ConfigureAwait(false);
        return [.. songs.Select(placed => new PlaylistLine(placed.Song.Id, places.Locate(placed.Place), placed.Song.Title, placed.Song.Artist, Seconds(placed.Song), placed.Song))];
    }

    private static PlaylistSummary Summarise(StoredPlaylist playlist, List<PlaylistLine> lines, bool isSmart)
    {
        var songs = lines.Select(line => line.Song).OfType<Song>().ToList();
        return new PlaylistSummary(
            playlist.Id,
            playlist.Name,
            PlaylistPlaces.ShownPath(playlist.FileName),
            isSmart,
            songs.Count,
            songs.Aggregate(TimeSpan.Zero, (total, song) => total + (song.Duration ?? TimeSpan.Zero)),
            lines.Count - songs.Count,
            playlist.Created,
            playlist.Changed,
            [.. songs.Where(song => song.HasCover).Select(song => song.AlbumId).OfType<string>().Distinct().Take(MostCovers)],
            playlist.Document.Comment,
            playlist.Document.Owner,
            !playlist.Document.IsPrivate);
    }

    private async Task<Dictionary<SongPlace, Held>> FindHeldAsync(
        IReadOnlyList<StoredPlaylist> playlists,
        MusicScope scope,
        CancellationToken cancellationToken)
    {
        var wanted = playlists.SelectMany(playlist => playlist.Document.Entries)
            .Select(entry => places.Resolve(entry.Location))
            .OfType<SongPlace>()
            .ToHashSet();
        if (wanted.Count == 0)
        {
            return [];
        }

        var paths = wanted.Select(place => place.Path).Distinct().ToArray();
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var rows = await context.Songs.Within(scope).AsNoTracking()
            .Where(song => paths.Contains(song.Path))
            .Select(song => new { song.RootId, song.Path, song.SongId, song.Song })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return rows.Where(row => wanted.Contains(new SongPlace(row.RootId, row.Path)))
            .ToDictionary(row => new SongPlace(row.RootId, row.Path), row => new Held(row.SongId, row.Song));
    }

    public static int? Seconds(Song song) => song.Duration is { } length ? (int)Math.Round(length.TotalSeconds) : null;
}
