using Fonoteca.Library.Retrieval;

namespace Fonoteca.Library.Transcoding;

public sealed record TranscodeChoice(TranscodeFormat Format, int Kbps)
{
    private const string OriginalFormat = "raw";

    /// <summary>
    /// What to turn a file into for a client that prefers <paramref name="format"/> and takes at
    /// most <paramref name="maximumKbps"/>, either of which it may not say. Null where the file is
    /// to be sent as it is. A format that is not offered gets Opus.
    /// <paramref name="ceilingKbps"/> is the most the listener may be sent, 0 for any: it holds
    /// also where the client asks for the original, and it only ever lowers a bitrate.
    /// </summary>
    public static TranscodeChoice? For(SongFile file, string? format, int maximumKbps, int ceilingKbps = 0)
    {
        if (string.Equals(format, OriginalFormat, StringComparison.OrdinalIgnoreCase))
        {
            if (ceilingKbps == 0 || file.BitRateKbps <= ceilingKbps)
            {
                return null;
            }

            (format, maximumKbps) = (null, 0);
        }

        var limit = Tighter(Math.Max(0, maximumKbps), ceilingKbps);
        var keepsFormat = string.IsNullOrEmpty(format)
            || format.Equals(file.Suffix, StringComparison.OrdinalIgnoreCase);
        var fits = limit == 0 || file.BitRateKbps <= limit;
        if (keepsFormat && fits)
        {
            return null;
        }

        var target = TranscodeFormat.Find(format ?? string.Empty) ?? TranscodeFormat.Opus;
        var wanted = maximumKbps > 0 ? maximumKbps : target.DefaultKbps;
        return new TranscodeChoice(target, TranscodeFormat.Clamp(Tighter(wanted, ceilingKbps)));
    }

    /// <summary>The smaller of two limits, where 0 is none.</summary>
    public static int Tighter(int kbps, int otherKbps) =>
        kbps == 0 || (otherKbps > 0 && otherKbps < kbps) ? otherKbps : kbps;
}
