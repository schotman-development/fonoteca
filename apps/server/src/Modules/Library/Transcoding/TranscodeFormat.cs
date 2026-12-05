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

    /// <summary>The names its container goes by, the first the one it is said to be.</summary>
    public IReadOnlyList<string> Containers { get; private init; } = [];

    public bool IsLossless { get; private init; }

    /// <summary>The AAC profile and the like, where the encoder makes one.</summary>
    public string? Profile { get; private init; }

    // Ascending; empty where the encoder takes any.
    private int[] SampleRates { get; init; } = [];

    private static readonly int[] BitDepths = [16, 24];

    public const int MinimumKbps = 32;
    public const int MaximumKbps = 320;

    // Left to vary freely, opus goes well past the bitrate asked for: 51 kbps where 32 was.
    public static readonly TranscodeFormat Opus =
        new("opus", "audio/ogg", "libopus", "opus", 128)
        {
            EncoderOptions = ["-vbr", "constrained"],

            // libopus takes 256 a channel and refuses more, which a mono song would ask of it.
            EncoderMaximumKbps = 256,
            Containers = ["ogg", "oga", "opus"],

            // Whatever goes in, opus comes out at 48 kHz.
            SampleRates = [48000],
        };
    public static readonly TranscodeFormat Mp3 = new("mp3", "audio/mpeg", "libmp3lame", "mp3", 192)
    {
        Containers = ["mp3", "mpeg"],
        SampleRates = [8000, 11025, 12000, 16000, 22050, 24000, 32000, 44100, 48000],
    };

    public static readonly TranscodeFormat Aac = new("aac", "audio/aac", "aac", "adts", 256)
    {
        Containers = ["aac", "adts"],
        Profile = "LC",
        SampleRates = [7350, 8000, 11025, 12000, 16000, 22050, 24000, 32000, 44100, 48000, 64000, 88200, 96000],
    };

    /// <summary>Only for a decision: <c>stream</c> does not offer it.</summary>
    public static readonly TranscodeFormat Flac = new("flac", "audio/flac", "flac", "flac", 0)
    {
        Containers = ["flac"],
        IsLossless = true,
    };

    /// <summary>AAC in an MPEG transport stream, the container HLS segments come in.</summary>
    public static readonly TranscodeFormat HlsSegment = new("ts", "video/mp2t", "aac", "mpegts", 192);

    private static readonly TranscodeFormat[] Askable = [Opus, Mp3, Aac];

    public static TranscodeFormat? Find(string suffix) =>
        Array.Find(Askable, format => format.Suffix.Equals(suffix, StringComparison.OrdinalIgnoreCase));

    /// <summary>What a player can be offered in a transcode decision.</summary>
    public static TranscodeFormat? FindTarget(string suffix) =>
        Flac.Suffix.Equals(suffix, StringComparison.OrdinalIgnoreCase) ? Flac : Find(suffix);

    /// <summary>The rate to encode at: the source's, or the nearest above it that the encoder takes.</summary>
    public int? RateFor(int? sourceRate)
    {
        if (SampleRates.Length == 0)
        {
            return sourceRate;
        }

        if (sourceRate is not { } rate)
        {
            return SampleRates is [var only] ? only : null;
        }

        var atOrAbove = Array.Find(SampleRates, taken => taken >= rate);
        return atOrAbove > 0 ? atOrAbove : SampleRates[^1];
    }

    public long? RateAtOrBelow(long most) =>
        SampleRates.Length == 0 ? most > 0 ? most : null : AtOrBelow(SampleRates, most);

    public static int DepthFor(int sourceDepth) => sourceDepth > BitDepths[0] ? BitDepths[^1] : BitDepths[0];

    public static long? DepthAtOrBelow(long most) => AtOrBelow(BitDepths, most);

    private static long? AtOrBelow(int[] ascending, long most) =>
        ascending.LastOrDefault(taken => taken <= most) is > 0 and var found ? found : null;

    public static int Clamp(int kbps) => Math.Clamp(kbps, MinimumKbps, MaximumKbps);
}
