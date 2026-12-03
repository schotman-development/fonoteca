using Fonoteca.Library.Retrieval;

namespace Fonoteca.Library.Transcoding;

public sealed record TranscodeChoice(TranscodeFormat Format, int Kbps)
{
    private const string OriginalFormat = "raw";

    /// <summary>
    /// What to turn a file into for a client that prefers <paramref name="format"/> and takes at
    /// most <paramref name="maximumKbps"/>, either of which it may not say. Null where the file is
    /// to be sent as it is. A format that is not offered gets Opus.
    /// </summary>
    public static TranscodeChoice? For(SongFile file, string? format, int maximumKbps)
    {
        if (string.Equals(format, OriginalFormat, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var limit = Math.Max(0, maximumKbps);
        var keepsFormat = string.IsNullOrEmpty(format)
            || format.Equals(file.Suffix, StringComparison.OrdinalIgnoreCase);
        var fits = limit == 0 || file.BitRateKbps <= limit;
        if (keepsFormat && fits)
        {
            return null;
        }

        var target = TranscodeFormat.Find(format ?? string.Empty) ?? TranscodeFormat.Opus;
        return new TranscodeChoice(target, TranscodeFormat.Clamp(limit > 0 ? limit : target.DefaultKbps));
    }
}
