namespace Fonoteca.Acquisition.Download;

internal static class Eta
{
    /// <summary>
    /// How long the rest takes at the speed so far; null before anything has arrived or once nothing is
    /// left. The arguments count from the start of this run of fetching, not of the album.
    /// </summary>
    public static int? SecondsLeft(long bytesDone, long? bytesTotal, TimeSpan elapsed)
    {
        if (bytesTotal is not { } total || bytesDone <= 0 || elapsed <= TimeSpan.Zero || total <= bytesDone)
        {
            return null;
        }

        var bytesPerSecond = bytesDone / elapsed.TotalSeconds;
        return (int)Math.Ceiling((total - bytesDone) / bytesPerSecond);
    }
}
