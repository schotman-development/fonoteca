namespace Fonoteca.Listening.Plays;

/// <summary>How long a song that was started counts as playing.</summary>
public static class NowPlayingSpan
{
    private static readonly TimeSpan UnknownLength = TimeSpan.FromMinutes(10);

    public static TimeSpan Of(TimeSpan? songLength) =>
        songLength is { } length && length > TimeSpan.Zero ? length : UnknownLength;
}
