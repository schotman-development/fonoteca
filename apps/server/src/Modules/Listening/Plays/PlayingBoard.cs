using System.Collections.Concurrent;
using Fonoteca.Listening.Accounts;

namespace Fonoteca.Listening.Plays;

/// <summary>
/// What each player is playing at the moment. It is kept in memory only: a playback outlasts its
/// player by at most half an hour, so a restart loses nothing worth keeping.
/// </summary>
internal sealed class PlayingBoard(TimeProvider time)
{
    private readonly ConcurrentDictionary<(string Username, string Player), Playback> _playing = new();

    private int _players;

    public void List(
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

    /// <summary>
    /// Ends the playback the report is a stop of, and says whether there was one: the same song
    /// still listed for that player. Of two stops arriving at once, only one gets true.
    /// </summary>
    public bool TryEnd(Account account, PlaybackReport report)
    {
        var key = (account.Username, report.PlayerName);
        var isRunning = _playing.TryGetValue(key, out var playback)
            && playback.Entry.SongId == report.SongId
            && playback.Until > time.GetUtcNow();
        return isRunning && _playing.TryRemove(KeyValuePair.Create(key, playback!));
    }

    public IReadOnlyList<PlayingNow> Now() =>
        _playing.Values
            .Where(playing => playing.Until > time.GetUtcNow())
            .Select(AsOfNow)
            .ToList();

    public void Forget(string username)
    {
        foreach (var key in _playing.Keys.Where(key => key.Username == username))
        {
            _playing.TryRemove(key, out _);
        }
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

    private sealed record Playback(PlayingNow Entry, TimeSpan? SongLength, DateTimeOffset Until);
}
