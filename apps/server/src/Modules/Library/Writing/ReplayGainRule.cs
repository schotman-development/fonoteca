using System.Globalization;

namespace Fonoteca.Library.Writing;

/// <summary>What the analysis pass's figures become as ReplayGain 2.0 states them.</summary>
internal static class ReplayGainRule
{
    /// <summary>ReplayGain 2.0's reference loudness, LUFS.</summary>
    public const double ReferenceLufs = -18;

    /// <summary>The track gain in dB, as the tags carry it: "-6.23 dB". Null where the file has no loudness.</summary>
    public static string? Gain(double? integratedLufs) =>
        integratedLufs is { } lufs
            ? Math.Round(ReferenceLufs - lufs, 2).ToString("0.00", CultureInfo.InvariantCulture) + " dB"
            : null;

    /// <summary>The sample peak as a linear amplitude: "0.988553". Null where the file has no peak.</summary>
    public static string? Peak(double? peakDb) =>
        peakDb is { } db
            ? Math.Round(Math.Pow(10, db / 20), 6).ToString("0.000000", CultureInfo.InvariantCulture)
            : null;

    /// <summary>What the file should carry; a figure the analysis could not give is left out, never written blank.</summary>
    public static TagSet Edit(double? integratedLufs, double? peakDb)
    {
        var edit = TagSet.Empty;
        if (Gain(integratedLufs) is { } gain)
        {
            edit = edit.With(TagField.ReplayGainTrackGain, gain);
        }

        return Peak(peakDb) is { } peak ? edit.With(TagField.ReplayGainTrackPeak, peak) : edit;
    }
}
