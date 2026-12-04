namespace Fonoteca.Library.Transcoding;

public static class TranscodeStart
{
    /// <summary>
    /// Where to begin for a client that asks for <paramref name="seconds"/> into a song. Null is the
    /// beginning, which is also the answer to an offset at or past the end.
    /// </summary>
    public static TimeSpan? At(int? seconds, TimeSpan? duration)
    {
        if (seconds is not > 0)
        {
            return null;
        }

        var start = TimeSpan.FromSeconds(seconds.Value);
        // A length of nothing is one not known.
        return duration is null || duration == TimeSpan.Zero || start < duration ? start : null;
    }
}
