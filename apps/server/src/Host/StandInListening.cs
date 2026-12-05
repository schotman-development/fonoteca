using System.Collections.Concurrent;
using Fonoteca.Listening.Accounts;
using Fonoteca.Listening.Hearts;
using Fonoteca.Listening.PlayQueues;
using Fonoteca.Listening.Plays;

namespace Fonoteca.Host;

/// <summary>
/// What was hearted, rated, played and queued, kept until the host stops, until the Listening module keeps
/// any of it.
/// </summary>
internal sealed class StandInListening(TimeProvider time) : IHearts, IRatings, IPlayHistory, IPlayQueues
{
    private readonly ConcurrentDictionary<(string Username, string Id), DateTimeOffset> _hearts = new();
    private readonly ConcurrentDictionary<(string Username, string Id), int> _ratings = new();
    private readonly ConcurrentDictionary<string, ConcurrentQueue<Play>> _plays = new();
    private readonly ConcurrentDictionary<(string Username, string Player), Playback> _playing = new();

    private readonly ConcurrentDictionary<string, PlayQueueSave> _queues = new();

    private int _players;

    public Task<IReadOnlyList<Heart>> GetHeartedAsync(Account account, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Heart>>(_hearts
            .Where(heart => heart.Key.Username == account.Username)
            .OrderByDescending(heart => heart.Value)
            .Select(heart => new Heart(heart.Key.Id, heart.Value))
            .ToList());

    public Task AddAsync(Account account, IReadOnlyList<string> ids, CancellationToken cancellationToken)
    {
        foreach (var id in ids)
        {
            _hearts.TryAdd((account.Username, id), time.GetUtcNow());
        }

        return Task.CompletedTask;
    }

    public Task RemoveAsync(Account account, IReadOnlyList<string> ids, CancellationToken cancellationToken)
    {
        foreach (var id in ids)
        {
            _hearts.TryRemove((account.Username, id), out _);
        }

        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<string>> GetHighestRatedAsync(Account account, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<string>>(RatingsOf(account)
            .OrderByDescending(rating => rating.Value)
            .Select(rating => rating.Key.Id)
            .ToList());

    public Task<IReadOnlyDictionary<string, int>> GetRatingsAsync(
        Account account,
        CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<string, int>>(
            RatingsOf(account).ToDictionary(rating => rating.Key.Id, rating => rating.Value));

    public Task SetAsync(Account account, IReadOnlyList<string> ids, int rating, CancellationToken cancellationToken)
    {
        foreach (var id in ids)
        {
            if (rating == 0)
            {
                _ratings.TryRemove((account.Username, id), out _);
            }
            else
            {
                _ratings[(account.Username, id)] = rating;
            }
        }

        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<string>> GetMostPlayedAlbumsAsync(
        Account account,
        CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<string>>(AlbumPlaysOf(account)
            .OrderByDescending(album => album.Count())
            .Select(album => album.Key)
            .ToList());

    public Task<IReadOnlyList<string>> GetRecentlyPlayedAlbumsAsync(
        Account account,
        CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<string>>(AlbumPlaysOf(account)
            .OrderByDescending(album => album.Max(play => play.At))
            .Select(album => album.Key)
            .ToList());

    public Task<IReadOnlyDictionary<string, PlayTally>> GetTalliesAsync(
        Account account,
        CancellationToken cancellationToken)
    {
        var songs = PlaysOf(account).GroupBy(play => play.SongId);
        return Task.FromResult<IReadOnlyDictionary<string, PlayTally>>(songs
            .Concat(AlbumPlaysOf(account))
            .ToDictionary(group => group.Key, group => new PlayTally(group.Count(), group.Max(play => play.At))));
    }

    public Task RecordAsync(Account account, IReadOnlyList<Play> plays, CancellationToken cancellationToken)
    {
        var played = _plays.GetOrAdd(account.Username, _ => new());
        foreach (var play in plays)
        {
            played.Enqueue(play);
        }

        return Task.CompletedTask;
    }

    public Task StartPlayingAsync(
        Account account,
        string songId,
        TimeSpan? songLength,
        string playerName,
        CancellationToken cancellationToken)
    {
        List(account, songId, playerName, songLength, NowPlayingSpan.Of(songLength), timeline: null);
        return Task.CompletedTask;
    }

    public Task ReportPlaybackAsync(Account account, PlaybackReport report, CancellationToken cancellationToken)
    {
        var timeline = report.Timeline;
        if (timeline.State != PlaybackState.Stopped)
        {
            var listedFor = PlaybackRules.ListedFor(timeline, report.SongLength);
            List(account, report.SongId, report.PlayerName, report.SongLength, listedFor, timeline);
            return Task.CompletedTask;
        }

        var key = (account.Username, report.PlayerName);
        var now = time.GetUtcNow();
        var isRunning = _playing.TryGetValue(key, out var playback)
            && playback.Entry.SongId == report.SongId
            && playback.Until > now;

        // Of two stops arriving at once, only the one that removes the entry counts.
        if (!isRunning || !_playing.TryRemove(KeyValuePair.Create(key, playback!)))
        {
            return Task.CompletedTask;
        }

        return !report.IsScrobbleIgnored && PlaybackRules.IsPlay(timeline.Position, report.SongLength)
            ? RecordAsync(account, [new Play(report.SongId, report.AlbumId, now)], cancellationToken)
            : Task.CompletedTask;
    }

    public Task<IReadOnlyList<PlayingNow>> GetPlayingNowAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<PlayingNow>>(_playing.Values
            .Where(playing => playing.Until > time.GetUtcNow())
            .Select(AsOfNow)
            .ToList());

    Task<PlayQueueSave?> IPlayQueues.FindAsync(Account account, CancellationToken cancellationToken) =>
        Task.FromResult(_queues.GetValueOrDefault(account.Username));

    public Task SaveAsync(
        Account account,
        PlayQueueState queue,
        string changedBy,
        CancellationToken cancellationToken)
    {
        _queues[account.Username] = new PlayQueueSave(queue, changedBy, time.GetUtcNow());
        return Task.CompletedTask;
    }

    /// <summary>Everything kept about an album, under the id it has now.</summary>
    public void Rename(string oldId, string newId)
    {
        foreach (var key in _hearts.Keys.Where(key => key.Id == oldId))
        {
            if (_hearts.TryRemove(key, out var at))
            {
                _hearts.TryAdd((key.Username, newId), at);
            }
        }

        foreach (var key in _ratings.Keys.Where(key => key.Id == oldId))
        {
            if (_ratings.TryRemove(key, out var rating))
            {
                _ratings.TryAdd((key.Username, newId), rating);
            }
        }

        foreach (var username in _plays.Keys)
        {
            _plays[username] = new ConcurrentQueue<Play>(_plays[username]
                .Select(play => play.AlbumId == oldId ? play with { AlbumId = newId } : play));
        }
    }

    /// <summary>Drops all that was an account's.</summary>
    public void Forget(string username)
    {
        foreach (var key in _hearts.Keys.Where(key => key.Username == username))
        {
            _hearts.TryRemove(key, out _);
        }

        foreach (var key in _ratings.Keys.Where(key => key.Username == username))
        {
            _ratings.TryRemove(key, out _);
        }

        foreach (var key in _playing.Keys.Where(key => key.Username == username))
        {
            _playing.TryRemove(key, out _);
        }

        _plays.TryRemove(username, out _);
        _queues.TryRemove(username, out _);
    }

    private void List(
        Account account,
        string songId,
        string playerName,
        TimeSpan? songLength,
        TimeSpan listedFor,
        PlaybackTimeline? timeline)
    {
        var now = time.GetUtcNow();
        var key = (account.Username, playerName);
        var playerId = _playing.TryGetValue(key, out var before)
            ? before.Entry.PlayerId
            : Interlocked.Increment(ref _players);
        var entry = new PlayingNow(account.Username, songId, now, playerId, playerName, timeline);
        _playing[key] = new Playback(entry, songLength, now + listedFor);
    }

    private PlayingNow AsOfNow(Playback playback) =>
        playback.Entry.Timeline is { } reported
            ? playback.Entry with
            {
                Timeline = reported with
                {
                    Position = PlaybackRules.PositionAt(
                        reported,
                        time.GetUtcNow() - playback.Entry.Since,
                        playback.SongLength),
                },
            }
            : playback.Entry;

    private IEnumerable<KeyValuePair<(string Username, string Id), int>> RatingsOf(Account account) =>
        _ratings.Where(rating => rating.Key.Username == account.Username);

    private ConcurrentQueue<Play> PlaysOf(Account account) =>
        _plays.GetValueOrDefault(account.Username) ?? new ConcurrentQueue<Play>();

    private IEnumerable<IGrouping<string, Play>> AlbumPlaysOf(Account account) =>
        PlaysOf(account).Where(play => play.AlbumId is not null).GroupBy(play => play.AlbumId!);

    private sealed record Playback(PlayingNow Entry, TimeSpan? SongLength, DateTimeOffset Until);
}
