using System.Globalization;
using Fonoteca.Sdk.Downloads;

namespace Fonoteca.Sdk.Audio;

/// <summary>
/// How audio is named for a person: <c>FLAC 24/96</c> for lossless, <c>MP3 320</c> for lossy. One
/// spelling for what the library holds and what a provider offers, so the two can be set side by side.
/// </summary>
public static class AudioFormatText
{
    /// <summary>A codec as ffprobe or a provider names it, as a person would write it; null where unknown.</summary>
    public static string CodecName(string? codec, bool isLossless)
    {
        if (string.IsNullOrWhiteSpace(codec))
        {
            return isLossless ? "Lossless" : "Lossy";
        }

        var lower = codec.Trim().ToLowerInvariant();
        return lower switch
        {
            "flac" => "FLAC",
            "alac" => "ALAC",
            "mp3" => "MP3",
            "aac" => "AAC",
            "opus" => "Opus",
            "vorbis" => "Vorbis",
            "wavpack" => "WavPack",
            "ape" => "APE",
            _ when lower.StartsWith("pcm", StringComparison.Ordinal) => "WAV",
            _ when lower.StartsWith("dsd", StringComparison.Ordinal) => "DSD",
            _ when lower.StartsWith("wma", StringComparison.Ordinal) => "WMA",
            _ => lower.ToUpperInvariant(),
        };
    }

    /// <summary>
    /// What follows the codec: bit depth and sampling rate where lossless (<c>24/96</c>, <c>44.1 kHz</c> where
    /// the depth is unknown), the bit rate where lossy. Null where nothing is known.
    /// </summary>
    public static string? Detail(bool isLossless, int? bitDepth, double? sampleRateHz, int? bitrateKbps)
    {
        if (!isLossless)
        {
            return bitrateKbps is > 0 ? bitrateKbps.Value.ToString(CultureInfo.InvariantCulture) : null;
        }

        var rate = sampleRateHz is > 0 ? KiloHertz(sampleRateHz.Value) : null;
        return (bitDepth, rate) switch
        {
            ({ } depth, { } khz) => $"{depth}/{khz}",
            (null, { } khz) => $"{khz} kHz",
            ({ } depth, null) => $"{depth}-bit",
            _ => null,
        };
    }

    public static string Of(string? codec, bool isLossless, int? bitDepth, double? sampleRateHz, int? bitrateKbps)
    {
        var name = CodecName(codec, isLossless);
        return Detail(isLossless, bitDepth, sampleRateHz, bitrateKbps) is { } detail ? $"{name} {detail}" : name;
    }

    /// <summary>What a provider says it sells, in the words used for what the library holds.</summary>
    public static string Of(OfferedQuality quality) =>
        Of(quality.Codec, quality.Lossless, quality.BitDepth, quality.SampleRateHz, quality.BitrateKbps);

    private static string KiloHertz(double hertz) => (hertz / 1000).ToString("0.###", CultureInfo.InvariantCulture);
}
