using System.Collections.Concurrent;
using Fonoteca.Listening.Accounts;
using Fonoteca.Listening.Hearts;
using Fonoteca.Listening.Plays;

namespace Fonoteca.Host;

/// <summary>
/// What was hearted, rated and played, kept until the host stops, until the Listening module keeps
/// any of it.
/// </summary>
internal sealed class StandInListening(TimeProvider time) : IHearts, IRatings, IPlayHistory
{
    private readonly ConcurrentDictionary<(string Username, string Id), DateTimeOffset> _hearts = new();
    private readonly ConcurrentDictionary<(string Username, string Id), int> _ratings = new();
    private readonly ConcurrentQueue<(string Username, Play Play)> _plays = new();
    private readonly ConcurrentDictionary<(string Username, string Player), (PlayingNow Entry, DateTimeOffset Until)>
        _playing = new();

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
        foreach (var play in plays)
        {
            _plays.Enqueue((account.Username, play));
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
        var now = time.GetUtcNow();
        var key = (account.Username, playerName);
        var playerId = _playing.TryGetValue(key, out var before)
            ? before.Entry.PlayerId
            : Interlocked.Increment(ref _players);
        var entry = new PlayingNow(account.Username, songId, now, playerId, playerName);
        _playing[key] = (entry, now + NowPlayingSpan.Of(songLength));
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<PlayingNow>> GetPlayingNowAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<PlayingNow>>(_playing.Values
            .Where(playing => playing.Until > time.GetUtcNow())
            .Select(playing => playing.Entry)
            .ToList());

    private IEnumerable<KeyValuePair<(string Username, string Id), int>> RatingsOf(Account account) =>
        _ratings.Where(rating => rating.Key.Username == account.Username);

    private IEnumerable<Play> PlaysOf(Account account) =>
        _plays.Where(played => played.Username == account.Username).Select(played => played.Play);

    private IEnumerable<IGrouping<string, Play>> AlbumPlaysOf(Account account) =>
        PlaysOf(account).Where(play => play.AlbumId is not null).GroupBy(play => play.AlbumId!);
}
