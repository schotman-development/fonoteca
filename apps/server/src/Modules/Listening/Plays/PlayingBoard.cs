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

    /// <summary>
    /// Lists the song for the player, replacing what it was playing, and says whether it did. A
    /// starting report of the song the player already reports as playing is a late one, and would
    /// only freeze the position at where the song began.
    /// </summary>
    public bool List(
        Account account,
        string songId,
        string playerName,
        TimeSpan? songLength,
        TimeSpan listedFor,
        PlaybackTimeline? timeline)
    {
        var now = time.GetUtcNow();
        var key = (account.Username, playerName);
        var isKnown = _playing.TryGetValue(key, out var before);
        if (isKnown && IsLateStart(before!, songId, timeline, now))
        {
            return false;
        }

        var playerId = isKnown ? before!.Entry.PlayerId : Interlocked.Increment(ref _players);
        var entry = new PlayingNow(account.Username, songId, now, playerId, playerName, timeline);
        _playing[key] = new Playback(entry, songLength, now + listedFor);
        return true;
    }

    /// <summary>
    /// Ends the playback the report is a stop of, and says whether there was one: the same song
    /// still listed for that player. Of two stops arriving at once, only one gets true.
    /// </summary>
    public bool TryEnd(Account account, PlaybackReport report)
    {
        var key = (account.Username, report.PlayerName);

        // A report of the same player may replace the entry between the read and the removal; the
        // stop then ends the replacement, as if it had come after it.
        while (_playing.TryGetValue(key, out var playback))
        {
            var isRunning = playback.Entry.SongId == report.SongId && playback.Until > time.GetUtcNow();
            if (!isRunning)
            {
                return false;
            }

            if (_playing.TryRemove(KeyValuePair.Create(key, playback)))
            {
                return true;
            }
        }

        return false;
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

    // A repeat of `starting` for the song already playing is a retry or a late duplicate, so it must not reset a
    // playback that is further on (Chris's decision, 2026-12-09; R104 reads as a restart and is not followed here).
    private static bool IsLateStart(Playback listed, string songId, PlaybackTimeline? timeline, DateTimeOffset now) =>
        timeline?.State == PlaybackState.Starting
        && listed.Entry.SongId == songId
        && listed.Entry.Timeline?.State == PlaybackState.Playing
        && listed.Until > now;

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
