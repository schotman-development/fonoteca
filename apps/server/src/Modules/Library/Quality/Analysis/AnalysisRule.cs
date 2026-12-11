using System.Globalization;
using System.Text.RegularExpressions;

namespace Fonoteca.Library.Quality.Analysis;

/// <summary>What the analysis filters measured of one file; a figure ffmpeg could not give is null.</summary>
/// <param name="IntegratedLufs">Loudness over the whole file, EBU R128.</param>
/// <param name="PeakDb">The highest sample, in dB below full scale (0 is full scale).</param>
/// <param name="BitDepth">The depth the samples really use, which for padded audio is less than the container's.</param>
internal sealed record Measurement(double? IntegratedLufs, double? PeakDb, int? BitDepth);

internal static partial class AnalysisRule
{
    /// <summary>The ffmpeg arguments that print the three figures; the sound itself is thrown away.</summary>
    public static IReadOnlyList<string> Arguments(string path) =>
    [
        "-nostdin", "-hide_banner", "-protocol_whitelist", "file", "-i", "file:" + path, "-map", "0:a:0",
        "-af", "ebur128=peak=sample:framelog=quiet,astats=measure_perchannel=none:measure_overall=Bit_depth",
        "-f", "null", "-",
    ];

    /// <summary>Null where ffmpeg ended with an error or printed none of it, such as a file it cannot decode.</summary>
    public static Measurement? Parse(int exitCode, string said)
    {
        if (exitCode != 0)
        {
            return null;
        }

        var loudness = Figure(IntegratedRegex(), said);
        var peak = Figure(PeakRegex(), said);
        var depth = BitDepthRegex().Match(said);
        var bitDepth = depth.Success ? int.Parse(depth.Groups[1].Value, CultureInfo.InvariantCulture) : (int?)null;
        return loudness is null && peak is null && bitDepth is null ? null : new Measurement(loudness, peak, bitDepth);
    }

    /// <summary>A file whose loudest sample reaches full scale may have been cut off there.</summary>
    public static bool IsClipped(double? peakDb) => peakDb >= 0;

    /// <summary>Silence is printed as -inf, which is no figure.</summary>
    private static double? Figure(Regex pattern, string said)
    {
        var match = pattern.Match(said);
        return match.Success && double.TryParse(match.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
            ? value
            : null;
    }

    [GeneratedRegex(@"Integrated loudness:\s*I:\s*(-?[\d.]+) LUFS")]
    private static partial Regex IntegratedRegex();

    [GeneratedRegex(@"Sample peak:\s*Peak:\s*(-?[\d.]+) dBFS")]
    private static partial Regex PeakRegex();

    /// <summary>astats prints four figures; the second told padded audio from real on ffmpeg 8.0.</summary>
    [GeneratedRegex(@"Bit depth: \d+/(\d+)/\d+/\d+")]
    private static partial Regex BitDepthRegex();
}
