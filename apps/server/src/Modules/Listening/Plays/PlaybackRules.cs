namespace Fonoteca.Listening.Plays;

/// <summary>What a player's reports of its position amount to.</summary>
public static class PlaybackRules
{
    private static readonly TimeSpan LongEnough = TimeSpan.FromMinutes(4);
    private static readonly TimeSpan GraceAfterTheEnd = TimeSpan.FromMinutes(30);

    // Bounds what a very slow rate or a song of unknown length would otherwise stretch without end.
    private static readonly TimeSpan Longest = TimeSpan.FromDays(1);

    /// <summary>Whether a song stopped here was played: half of it, or four minutes.</summary>
    public static bool IsPlay(TimeSpan position, TimeSpan? songLength) =>
        position >= (songLength is { } length && length > TimeSpan.Zero && length / 2 < LongEnough
            ? length / 2
            : LongEnough);

    /// <summary>
    /// How long after a report the playback stays listed without another: until half an hour after
    /// the song should have ended.
    /// </summary>
    public static TimeSpan ListedFor(PlaybackTimeline reported, TimeSpan? songLength)
    {
        var left = NowPlayingSpan.Of(songLength) - reported.Position;
        var toTheEnd = Math.Max(0, left.TotalSeconds) / reported.Rate;
        return TimeSpan.FromSeconds(Math.Min(toTheEnd + GraceAfterTheEnd.TotalSeconds, Longest.TotalSeconds));
    }

    /// <summary>
    /// Where the song is <paramref name="elapsed"/> after the report. Only a playing one moves, and
    /// none passes the end of its song.
    /// </summary>
    public static TimeSpan PositionAt(PlaybackTimeline reported, TimeSpan elapsed, TimeSpan? songLength)
    {
        var moved = reported.State == PlaybackState.Playing
            ? Math.Max(0, elapsed.TotalSeconds) * reported.Rate
            : 0;
        var end = songLength is { } length && length > TimeSpan.Zero ? length : Longest;

        // Only the movement goes through a double: the reported position stays as it was, to the tick.
        var position = reported.Position
            + TimeSpan.FromTicks((long)Math.Round(Math.Min(moved, Longest.TotalSeconds) * TimeSpan.TicksPerSecond));
        return position < end ? position : end;
    }
}
