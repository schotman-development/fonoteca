using System.Text.Json.Serialization;
using Fonoteca.Library.Transcoding;

namespace Fonoteca.Library.Quality;

/// <summary>Lowest first, so the worst of several files is their minimum.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum QualityClass
{
    Lossy,
    CdQuality,
    HiRes,
}

/// <summary>What a file's codec, bit depth and sampling rate make of it, by what is stated and never guessed from a bit rate.</summary>
public static class AudioQuality
{
    public const int CdBitDepth = 16;
    public const int CdSamplingRate = 44_100;

    /// <summary>
    /// Where the codec is not stated the file counts as lossy: taking a lossy file for lossless would hide
    /// it from every upgrade list, and the other mistake costs a look.
    /// </summary>
    public static bool IsLossless(string? codec) =>
        !string.IsNullOrWhiteSpace(codec) && AudioNames.IsLossless(AudioNames.Codec(codec));

    /// <summary>
    /// Lossless audio beyond CD in depth or rate is hi-res. A depth not stated counts as CD's, so a
    /// lossless file is held to what it shows.
    /// </summary>
    public static QualityClass Classify(bool isLossless, int? bitDepth, int? samplingRate) =>
        !isLossless ? QualityClass.Lossy
        : bitDepth > CdBitDepth || samplingRate > CdSamplingRate ? QualityClass.HiRes
        : QualityClass.CdQuality;
}
