namespace Fonoteca.Library.Transcoding;

/// <summary>The names containers and codecs go by.</summary>
internal static class AudioNames
{
    private const string Pcm = "pcm";
    private const string Wav = "wav";

    private static readonly string[][] SameContainer =
    [
        ["aac", "adts", "m4a", "mp4", "m4b", "m4p"],
        ["mp3", "mpeg", "mp2"],
        ["ogg", "oga", "opus"],
        ["aif", "aiff"],
        ["asf", "wma"],
    ];

    private static readonly string[] Lossless =
        ["flac", "alac", Pcm, "wavpack", "ape", "tta", "tak", "shorten", "wmalossless", "mlp", "truehd"];

    public static bool IsLossless(string codec) => Lossless.Contains(codec) || IsDsd(codec);

    public static bool IsDsd(string codec) => codec.StartsWith("dsd", StringComparison.Ordinal);

    // ffprobe names every kind of PCM, DSD and WMA apart (pcm_s24be, dsd_lsbf_planar, wmav2), where a
    // client names the family.
    public static string Codec(string probed)
    {
        var codec = probed.ToLowerInvariant();
        return codec.StartsWith("pcm_", StringComparison.Ordinal) ? Pcm
            : codec.StartsWith("dsd_", StringComparison.Ordinal) ? "dsd"
            : codec is "wmav1" or "wmav2" or "wmapro" ? "wma"
            : codec;
    }

    public static bool IsContainer(string container, string asked) =>
        Same(container, asked)
        || SameContainer.Any(group => group.Contains(container) && group.Contains(asked.ToLowerInvariant()));

    // A browser that plays WAV names it as the codec too, which for the file is PCM.
    public static bool IsCodec(AudioDetails audio, string asked) =>
        Same(audio.Codec, Codec(asked))
        || (audio.Codec == Pcm && audio.Container == Wav && Same(asked, Wav));

    private static bool Same(string name, string other) => name.Equals(other, StringComparison.OrdinalIgnoreCase);
}
