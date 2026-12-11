using Fonoteca.Sdk.Audio;

namespace Fonoteca.Library.Quality;

/// <summary>One file's format as a line, in the words an album's and an offer's are told in.</summary>
public static class FileFormat
{
    public static string Text(string? codec, int? bitDepth, int? samplingRate, int? bitRateKbps) =>
        AudioFormatText.Of(codec, AudioQuality.IsLossless(codec), bitDepth, samplingRate, bitRateKbps);
}
