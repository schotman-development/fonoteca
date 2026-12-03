namespace Fonoteca.Library.Transcoding;

/// <summary>What a song can be turned into, and how ffmpeg is told to.</summary>
public sealed record TranscodeFormat(
    string Suffix,
    string ContentType,
    string Codec,
    string Muxer,
    int DefaultKbps)
{
    /// <summary>What the encoder is told besides the codec and the bitrate.</summary>
    public IReadOnlyList<string> EncoderOptions { get; private init; } = [];

    /// <summary>The most the encoder takes, where that is less than <see cref="MaximumKbps"/>.</summary>
    public int EncoderMaximumKbps { get; private init; } = MaximumKbps;

    public const int MinimumKbps = 32;
    public const int MaximumKbps = 320;

    // Left to vary freely, opus goes well past the bitrate asked for: 51 kbps where 32 was.
    public static readonly TranscodeFormat Opus =
        new("opus", "audio/ogg", "libopus", "opus", 128)
        {
            EncoderOptions = ["-vbr", "constrained"],

            // libopus takes 256 a channel and refuses more, which a mono song would ask of it.
            EncoderMaximumKbps = 256,
        };
    public static readonly TranscodeFormat Mp3 = new("mp3", "audio/mpeg", "libmp3lame", "mp3", 192);
    public static readonly TranscodeFormat Aac = new("aac", "audio/aac", "aac", "adts", 256);

    /// <summary>AAC in an MPEG transport stream, the container HLS segments come in.</summary>
    public static readonly TranscodeFormat HlsSegment = new("ts", "video/mp2t", "aac", "mpegts", 192);

    private static readonly TranscodeFormat[] Askable = [Opus, Mp3, Aac];

    public static TranscodeFormat? Find(string suffix) =>
        Array.Find(Askable, format => format.Suffix.Equals(suffix, StringComparison.OrdinalIgnoreCase));

    public static int Clamp(int kbps) => Math.Clamp(kbps, MinimumKbps, MaximumKbps);
}
