using Fonoteca.Library.Retrieval;
using Fonoteca.Library.Transcoding;

namespace Fonoteca.OpenSubsonic.Tests;

public sealed class TranscodeDeciderTests
{
    private static readonly SongFile Cd = new("/x", "flac", "audio/flac", 900)
    {
        Codec = "flac",
        Channels = 2,
        SampleRate = 44100,
        BitDepth = 16,
    };

    private static readonly SongFile Surround = Cd with { Channels = 6, SampleRate = 96000, BitDepth = 24 };

    private static readonly SongFile Lossy = new("/x", "m4a", "audio/mp4", 128)
    {
        Codec = "aac",
        Profile = "LC",
        Channels = 2,
        SampleRate = 44100,
    };

    [Theory]
    [InlineData("flac", "flac", true)]
    [InlineData("FLAC", "", true)]
    [InlineData("", "", true)]
    [InlineData("mp3", "", false)]
    [InlineData("", "alac", false)]
    public void TheFileIsPlayedWhereAProfileTakesIt(string container, string codec, bool plays)
    {
        var decision = Decide(Cd, new ClientCapabilities { DirectPlay = [Direct(container, codec)] });

        Assert.Equal(plays, decision.CanDirectPlay);
        Assert.Equal(plays ? 0 : 1, decision.Reasons.Count);
    }

    [Fact]
    public void ADirectPlayProfileBindsItsProtocolAndChannels()
    {
        Assert.False(Decide(Cd, new() { DirectPlay = [Direct("", "") with { Protocols = ["hls"] }] }).CanDirectPlay);
        Assert.False(Decide(Cd, new() { DirectPlay = [Direct("", "") with { MaximumChannels = 1 }] }).CanDirectPlay);
        Assert.True(Decide(Cd, new() { DirectPlay = [Direct("", "") with { MaximumChannels = 2 }] }).CanDirectPlay);
    }

    [Fact]
    public void ATranscodeHasNoMoreChannelsThanItsProfile()
    {
        var client = new ClientCapabilities { Transcodes = [new("", "mp3", "http", 1)] };

        Assert.Equal(1, Decide(Cd, client).Target!.Audio.Channels);
    }

    [Fact]
    public void ContainersAndWavGoByOtherNames()
    {
        var wav = new SongFile("/x", "wav", "audio/wav", 705) { Codec = "pcm_s24le" };

        Assert.True(Decide(Lossy, new() { DirectPlay = [Direct("mp4", "aac")] }).CanDirectPlay);
        Assert.True(Decide(wav, new() { DirectPlay = [Direct("wav", "wav")] }).CanDirectPlay);
        Assert.True(Decide(wav, new() { DirectPlay = [Direct("wav", "pcm")] }).CanDirectPlay);
    }

    [Theory]
    [InlineData("wmav2", "asf", "wma")]
    [InlineData("wmapro", "asf", "WMA")]
    [InlineData("dsd_lsbf_planar", "dsf", "dsd")]
    public void ACodecFamilyIsNamedAsTheClientNamesIt(string probed, string container, string asked)
    {
        var file = new SongFile("/x", container, "audio/x", 700) { Codec = probed };

        Assert.True(Decide(file, new() { DirectPlay = [Direct(container, asked)] }).CanDirectPlay);
    }

    [Theory]
    [InlineData(900_000, 0, true)]
    [InlineData(899_999, 0, false)]
    [InlineData(0, 900, true)]
    [InlineData(0, 899, false)]
    public void ABitRateLimitStopsPlayingTheFile(long maximum, int ceiling, bool plays)
    {
        var client = new ClientCapabilities { MaximumBitRate = maximum, DirectPlay = [Direct("", "")] };

        Assert.Equal(plays, TranscodeDecider.Decide(Cd, client, ceiling).CanDirectPlay);
    }

    [Theory]
    [InlineData(LimitComparison.AtMost, "48000", true, true)]
    [InlineData(LimitComparison.AtMost, "22050", true, false)]
    [InlineData(LimitComparison.AtMost, "22050", false, true)]
    [InlineData(LimitComparison.AtLeast, "44100", true, true)]
    [InlineData(LimitComparison.AtLeast, "44101", true, false)]
    [InlineData(LimitComparison.EqualTo, "48000,44100", true, true)]
    [InlineData(LimitComparison.NotEqualTo, "48000,44100", true, false)]
    public void ARequiredLimitStopsPlayingTheFile(
        LimitComparison comparison,
        string values,
        bool isRequired,
        bool plays)
    {
        var client = new ClientCapabilities
        {
            DirectPlay = [Direct("", "")],
            Codecs = [Limit("flac", AudioProperty.SampleRate, comparison, isRequired, values)],
        };

        Assert.Equal(plays, Decide(Cd, client).CanDirectPlay);
    }

    [Fact]
    public void ARequiredLimitOnWhatIsNotKnownIsNotMet()
    {
        var client = new ClientCapabilities
        {
            DirectPlay = [Direct("", "")],
            Codecs = [Limit("flac", AudioProperty.SampleRate, LimitComparison.AtMost, true, "96000")],
        };

        Assert.False(Decide(Cd with { SampleRate = null }, client).CanDirectPlay);
    }

    [Theory]
    [InlineData("LC", LimitComparison.EqualTo, "lc", true)]
    [InlineData("LC", LimitComparison.NotEqualTo, "LC", false)]
    [InlineData("LC", LimitComparison.AtMost, "HE", true)]
    [InlineData(null, LimitComparison.EqualTo, "LC", false)]
    [InlineData(null, LimitComparison.NotEqualTo, "LC", false)]
    [InlineData(null, LimitComparison.AtLeast, "LC", false)]
    public void ARequiredProfileLimitNeedsAKnownProfile(
        string? profile,
        LimitComparison comparison,
        string named,
        bool plays)
    {
        var client = new ClientCapabilities
        {
            DirectPlay = [Direct("", "")],
            Codecs = [new("aac", [new(AudioProperty.Profile, comparison, true) { Names = [named] }])],
        };

        Assert.Equal(plays, Decide(Lossy with { Profile = profile }, client).CanDirectPlay);
    }

    [Fact]
    public void ALimitOnBitDepthSaysNothingOfLossyAudio()
    {
        var client = new ClientCapabilities
        {
            DirectPlay = [Direct("", "")],
            Codecs = [Limit("aac", AudioProperty.BitDepth, LimitComparison.AtMost, true, "16")],
        };

        Assert.True(Decide(Lossy, client).CanDirectPlay);
    }

    [Theory]
    [InlineData("mp3", 0, 0, 192_000, 44100)]
    [InlineData("opus", 0, 0, 128_000, 48000)]
    [InlineData("aac", 160_500, 0, 160_000, 44100)]
    [InlineData("mp3", 256_000, 96_000, 96_000, 44100)]
    [InlineData("mp3", 900_000, 0, 320_000, 44100)]
    [InlineData("opus", 0, 900_000, 256_000, 48000)]
    public void ALosslessFileIsEncodedWithinTheLimits(
        string codec,
        long transcoded,
        long maximum,
        long bitRate,
        int rate)
    {
        var client = new ClientCapabilities
        {
            MaximumBitRate = maximum,
            MaximumTranscodedBitRate = transcoded,
            Transcodes = [Into(codec)],
        };

        var audio = Decide(Cd, client).Target!.Audio;

        Assert.Equal((bitRate, rate, 2), (audio.BitRate, audio.SampleRate, audio.Channels));
    }

    [Theory]
    [InlineData(0, 128_000)]
    [InlineData(96_000, 96_000)]
    public void ALossyFileIsNotEncodedAboveItsOwnRate(long maximum, long bitRate)
    {
        var client = new ClientCapabilities { MaximumBitRate = maximum, Transcodes = [Into("mp3")] };

        Assert.Equal(bitRate, Decide(Lossy, client).Target!.Audio.BitRate);
    }

    [Fact]
    public void ALimitUnderWhatAnEncoderTakesLeavesNothing() =>
        Assert.Null(Decide(Cd, new() { MaximumBitRate = 31_999, Transcodes = [Into("mp3")] }).Target);

    [Theory]
    [InlineData("mp3", "mp4", "http")]
    [InlineData("mp3", "", "hls")]
    [InlineData("vorbis", "ogg", "http")]
    [InlineData("flac", "ogg", "http")]
    public void AProfileThatCannotBeServedIsPassedOver(string codec, string container, string protocol)
    {
        var client = new ClientCapabilities
        {
            Transcodes = [new(container, codec, protocol, 0), Into("opus")],
        };

        Assert.Equal("opus", Decide(Cd, client).Target!.Format.Suffix);
    }

    [Fact]
    public void FlacKeepsWhatItCanOfALosslessSource()
    {
        var audio = Decide(Surround, new() { Transcodes = [Into("flac")] }).Target!.Audio;

        Assert.Equal((96000, 24, 2), (audio.SampleRate, audio.BitDepth, audio.Channels));
    }

    [Theory]
    [InlineData(352800, 88200)]
    [InlineData(705600, 88200)]
    [InlineData(384000, 96000)]
    public void FlacOfDsdIsPcmAtARateClientsTake(int dsdRate, int pcmRate)
    {
        var dsd = Cd with { Suffix = "dsf", Codec = "dsd_lsbf_planar", SampleRate = dsdRate, BitDepth = 1 };

        var audio = Decide(dsd, new() { Transcodes = [Into("flac")] }).Target!.Audio;

        Assert.Equal((pcmRate, 24, 2), (audio.SampleRate, audio.BitDepth, audio.Channels));
    }

    [Fact]
    public void FlacIsNotMadeOfALossyFileNorPastABitRateLimit()
    {
        Assert.Null(Decide(Lossy, new() { Transcodes = [Into("flac")] }).Target);
        Assert.Null(Decide(Cd, new() { MaximumBitRate = 899_999, Transcodes = [Into("flac")] }).Target);
    }

    [Theory]
    [InlineData("flac", AudioProperty.SampleRate, LimitComparison.AtMost, "50000", 50000, 24, 2)]
    [InlineData("flac", AudioProperty.BitDepth, LimitComparison.AtMost, "23", 96000, 16, 2)]
    [InlineData("flac", AudioProperty.Channels, LimitComparison.EqualTo, "1", 96000, 24, 1)]
    [InlineData("mp3", AudioProperty.SampleRate, LimitComparison.AtMost, "47000", 44100, null, 2)]
    [InlineData("mp3", AudioProperty.SampleRate, LimitComparison.EqualTo, "47000,32000", 32000, null, 2)]
    public void ALimitLowersWhatIsMade(
        string codec,
        AudioProperty property,
        LimitComparison comparison,
        string values,
        int rate,
        int? depth,
        int channels)
    {
        var client = new ClientCapabilities
        {
            Transcodes = [Into(codec)],
            Codecs = [Limit(codec, property, comparison, true, values)],
        };

        var audio = Decide(Surround, client).Target!.Audio;

        Assert.Equal((rate, depth, channels), (audio.SampleRate, audio.BitDepth, audio.Channels));
    }

    [Theory]
    [InlineData(true, null)]
    [InlineData(false, 32_000)]
    public void AnUnmeetableBitRateLimitKeepsTheProfileAtTheLeastTheEncoderMakes(bool isRequired, int? bitRate)
    {
        var client = new ClientCapabilities
        {
            Transcodes = [Into("mp3")],
            Codecs = [Limit("mp3", AudioProperty.BitRate, LimitComparison.AtMost, isRequired, "20000")],
        };

        Assert.Equal(bitRate, Decide(Cd, client).Target?.Audio.BitRate);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ALimitNothingCanMeetStopsAProfileOnlyWhereRequired(bool isRequired)
    {
        var client = new ClientCapabilities
        {
            Transcodes = [Into("opus")],
            Codecs = [Limit("opus", AudioProperty.SampleRate, LimitComparison.AtMost, isRequired, "44100")],
        };

        Assert.Equal(isRequired, Decide(Cd, client).Target is null);
    }

    private static PlaybackDecision Decide(SongFile file, ClientCapabilities client) =>
        TranscodeDecider.Decide(file, client, ceilingKbps: 0);

    private static DirectPlayProfile Direct(string container, string codec) =>
        new(container.Length > 0 ? [container] : [], codec.Length > 0 ? [codec] : [], [], 0);

    private static TranscodeProfile Into(string codec) => new(string.Empty, codec, "http", 0);

    private static CodecLimitations Limit(
        string codec,
        AudioProperty property,
        LimitComparison comparison,
        bool isRequired,
        string values) =>
        new(codec, [new(property, comparison, isRequired) { Numbers = values.Split(',').Select(long.Parse).ToList() }]);
}
