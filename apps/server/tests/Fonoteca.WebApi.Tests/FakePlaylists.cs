using Fonoteca.Library.Browsing;
using Fonoteca.Library.Lists;
using Fonoteca.Library.Playlists;

namespace Fonoteca.WebApi.Tests;

/// <summary>Playlists in memory, with the refusals the Library would give set by the test.</summary>
internal sealed class FakePlaylists : ILibraryPlaylists, IPlaylistImprovements, ILibraryLists
{
    public static readonly Song Alpha = Song("so-1", "Alpha", "Ann", "al-1");
    public static readonly Song Beta = Song("so-2", "Beta", "Bo", "al-2");

    public Dictionary<string, PlaylistRecord> Held { get; } = [];

    public PlaylistRefusal? Refuse { get; set; }

    public bool WritesAllowed { get; set; } = true;

    public string? ImprovementsAskedBy { get; private set; }

    public MusicScope? LastScope { get; private set; }

    public static Song Song(string id, string title, string artist, string albumId) => new()
    {
        Id = id,
        Title = title,
        Artist = artist,
        Album = "Album " + albumId,
        AlbumId = albumId,
        HasCover = true,
        Added = DateTimeOffset.UnixEpoch,
        Path = id + ".flac",
        Size = 1,
        Suffix = "flac",
        ContentType = "audio/flac",
        BitDepth = 16,
        SamplingRate = 44100,
        Duration = TimeSpan.FromSeconds(100),
    };

    public static PlaylistRecord Record(string id, string name, string? owner = null, bool isPublic = true, SmartRules? rules = null, params PlaylistLine[] lines)
    {
        var songs = lines.Select(line => line.Song).OfType<Song>().ToList();
        return new PlaylistRecord(
            new PlaylistSummary(id, name, $"Playlists/{name}.m3u8", rules is not null, songs.Count, TimeSpan.FromSeconds(100 * songs.Count), lines.Length - songs.Count, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, [.. songs.Select(song => song.AlbumId!).Distinct()], null, owner, isPublic),
            lines,
            rules,
            true);
    }

    public static PlaylistLine Line(Song song) => new(song.Id, song.Path, song.Title, song.Artist, 100, song);

    public static PlaylistLine MissingLine(string title) => new("missing:" + title, title + ".mp3", title, "Jackie", 200, null);

    public Task<IReadOnlyList<PlaylistRecord>> GetAllAsync(MusicScope scope, CancellationToken cancellationToken)
    {
        LastScope = scope;
        return Task.FromResult<IReadOnlyList<PlaylistRecord>>([.. Held.Values.OrderBy(record => record.Summary.Name)]);
    }

    public Task<PlaylistRecord?> FindAsync(string playlistId, MusicScope scope, CancellationToken cancellationToken) =>
        Task.FromResult(Held.GetValueOrDefault(playlistId));

    public Task<PlaylistRecord> CreateAsync(string name, string? owner, bool isPrivate, CancellationToken cancellationToken)
    {
        Throw();
        var record = Record("pl-" + name, name, owner, !isPrivate);
        Held[record.Summary.Id] = record;
        return Task.FromResult(record);
    }

    public async Task<PlaylistRecord?> ChangeAsync(string playlistId, MusicScope scope, Func<PlaylistRecord, Task<PlaylistChange>> change, CancellationToken cancellationToken)
    {
        Throw();
        if (!Held.TryGetValue(playlistId, out var record))
        {
            return null;
        }

        var wanted = await change(record).ConfigureAwait(false);
        var lines = wanted.Keys is { } keys
            ? keys.Select(key => record.Lines.FirstOrDefault(line => line.Key == key) ?? Line(key == Beta.Id ? Beta : Alpha)).ToArray()
            : [.. record.Lines];
        var changed = Record(playlistId, wanted.Name ?? record.Summary.Name, record.Summary.Owner, record.Summary.IsPublic, record.Rules, lines);
        Held[playlistId] = changed;
        return changed;
    }

    public Task<bool> DeleteAsync(string playlistId, CancellationToken cancellationToken)
    {
        Throw();
        return Task.FromResult(Held.Remove(playlistId));
    }

    public Task<SmartPreview> PreviewAsync(SmartRules rules, MusicScope scope, CancellationToken cancellationToken)
    {
        if (SmartRulesCheck.Problem(rules) is { } problem)
        {
            throw new PlaylistRefusedException(PlaylistRefusal.BadRules, problem);
        }

        return Task.FromResult(new SmartPreview([Alpha, Beta], TimeSpan.FromSeconds(200)));
    }

    public async Task<SmartSaveResult> CreateSmartAsync(string name, SmartRules rules, string? owner, MusicScope scope, CancellationToken cancellationToken)
    {
        var preview = await PreviewAsync(rules, scope, cancellationToken).ConfigureAwait(false);
        if (!WritesAllowed)
        {
            return new SmartSaveResult(false, preview, null);
        }

        var record = Record("pl-" + name, name, owner, true, rules, Line(Alpha), Line(Beta));
        Held[record.Summary.Id] = record;
        return new SmartSaveResult(true, preview, record);
    }

    public async Task<SmartSaveResult?> SaveRulesAsync(string playlistId, SmartRules rules, MusicScope scope, CancellationToken cancellationToken)
    {
        var preview = await PreviewAsync(rules, scope, cancellationToken).ConfigureAwait(false);
        return Held.TryGetValue(playlistId, out var record) && record.Rules is not null ? new SmartSaveResult(WritesAllowed, preview, record) : null;
    }

    public Task<IReadOnlyList<SmartField>> GetSmartFieldsAsync(MusicScope scope, CancellationToken cancellationToken) =>
        Task.FromResult(SmartFields.All);

    public Task<PlaylistImprovements?> FindAsync(string playlistId, string accountId, MusicScope scope, CancellationToken cancellationToken)
    {
        ImprovementsAskedBy = accountId;
        return Task.FromResult<PlaylistImprovements?>(Held.TryGetValue(playlistId, out var record) && record.Rules is null
            ? new PlaylistImprovements(
                [new RelinkSuggestion(1, "x.mp3", "Alpha", "Ann", "MP3", Alpha, "FLAC 16/44.1")],
                [new BetterQualitySuggestion("al-1", "Ann", "Album al-1", "FLAC 16/44.1", "FLAC 24/96", "qobuz", "q-1")],
                [new DuplicateSuggestion("Beta", "Bo", [0, 2])])
            : null);
    }

    public Task<int?> RelinkMissingFilesAsync(string playlistId, MusicScope scope, CancellationToken cancellationToken) =>
        Task.FromResult<int?>(Held.ContainsKey(playlistId) ? 1 : null);

    public Task<int?> RemoveDuplicatesAsync(string playlistId, MusicScope scope, CancellationToken cancellationToken) =>
        Task.FromResult<int?>(Held.ContainsKey(playlistId) ? 2 : null);

    public Task<IReadOnlyList<Song>> FindSongsAsync(IReadOnlyList<string> ids, MusicScope scope, CancellationToken cancellationToken)
    {
        LastScope = scope;
        return Task.FromResult<IReadOnlyList<Song>>([.. new[] { Alpha, Beta }.Where(song => ids.Contains(song.Id))]);
    }

    public Task<IReadOnlyList<AlbumSummary>> GetAlbumsAsync(AlbumQuery query, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<IReadOnlyList<Song>> GetRandomSongsAsync(RandomSongQuery query, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<IReadOnlyList<Song>> GetSongsByGenreAsync(GenreSongQuery query, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<IReadOnlyList<ArtistSummary>> FindArtistsAsync(IReadOnlyList<string> ids, MusicScope scope, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<IReadOnlyList<string>> GetSongIdsByArtistAsync(string artistId, MusicScope scope, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<IReadOnlyList<string>> GetSongIdsByArtistNameAsync(string artistName, MusicScope scope, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<IReadOnlyList<FoundFolder>> FindFoldersAsync(IReadOnlyList<string> ids, MusicScope scope, CancellationToken cancellationToken) => throw new NotSupportedException();

    private void Throw()
    {
        if (Refuse is { } refusal)
        {
            throw new PlaylistRefusedException(refusal, "Refused: " + refusal);
        }
    }
}
