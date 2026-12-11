using Fonoteca.Library.Browsing;
using Fonoteca.Library.Index;
using Microsoft.EntityFrameworkCore;

namespace Fonoteca.Library.Playlists;

/// <summary>The lines of a playlist for songs of the index.</summary>
internal sealed class PlaylistEntries(IDbContextFactory<LibraryDbContext> database, PlaylistPlaces places, SmartSongs smartSongs)
{
    private sealed record Copy(string SongId, int RootId, string Path, int? BitDepth, int? SamplingRate, int? BitRateKbps, Song Song) : ICopy;

    /// <summary>The best copy of each of these songs, within the scope; a song the library does not hold is not in the answer.</summary>
    public async Task<Dictionary<string, PlacedSong>> FindBestCopiesAsync(
        IReadOnlyCollection<string> songIds,
        MusicScope scope,
        CancellationToken cancellationToken)
    {
        if (songIds.Count == 0)
        {
            return [];
        }

        var ids = songIds.Distinct().ToArray();
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var copies = await context.Songs.Within(scope).AsNoTracking()
            .Where(song => ids.Contains(song.SongId))
            .Select(song => new Copy(song.SongId, song.RootId, song.Path, song.BitDepth, song.SamplingRate, song.BitRateKbps, song.Song))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return copies.GroupBy(copy => copy.SongId)
            .Select(group => CopyRank.Best(group))
            .ToDictionary(best => best.SongId, best => new PlacedSong(new SongPlace(best.RootId, best.Path), best.Song));
    }

    /// <summary>The line for a song, or null where its path could not be a line of a file.</summary>
    public PlaylistEntry? EntryOf(PlacedSong placed)
    {
        var location = places.Locate(placed.Place);
        return PlaylistText.CanHold(location) ? EntryOf(placed.Song, location) : null;
    }

    public static PlaylistEntry EntryOf(Song song, string location) => new(location)
    {
        Title = song.Title,
        Artist = song.Artist,
        Seconds = PlaylistResolver.Seconds(song),
        SongId = song.Id,
        RecordingId = song.MusicBrainzId,
    };

    /// <summary>
    /// The rules and the songs they choose now, as the lines of the file. Whatever the account that saves
    /// may see, the file holds the whole library's choice.
    /// </summary>
    public async Task<PlaylistDocument> SmartDocumentAsync(PlaylistDocument document, SmartRules rules, CancellationToken cancellationToken)
    {
        var songs = await smartSongs.FindAsync(rules, MusicScope.Everything, cancellationToken).ConfigureAwait(false);
        return document with
        {
            SmartRules = rules.ToJson(),
            Entries = [.. songs.Select(EntryOf).OfType<PlaylistEntry>()],
        };
    }
}
