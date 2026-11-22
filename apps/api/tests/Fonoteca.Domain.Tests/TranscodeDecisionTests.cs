using Fonoteca.Domain.Catalogue;

namespace Fonoteca.Domain.Tests;

public sealed class TranscodeDecisionTests
{
    private static readonly AudioQuality Flac = new()
    {
        Codec = "flac",
        SampleRateHz = 44100,
        Channels = 2,
        BitDepth = 16,
        BitrateBps = 900_000,
        IsLossless = true,
    };

    private static ClientProfile Client(long maxAudioBitrate = 0, long maxTranscodingBitrate = 0, string playsAs = "flac") => new()
    {
        MaxAudioBitrate = maxAudioBitrate,
        MaxTranscodingAudioBitrate = maxTranscodingBitrate,
        DirectPlayProfiles = [new() { Containers = [playsAs], AudioCodecs = [playsAs], Protocols = ["http"] }],
        TranscodingProfiles = [new() { Container = "ogg", AudioCodec = "opus", Protocol = "http" }],
    };

    [Fact]
    public void AFileTheClientPlaysGoesOutAsItIs()
    {
        var decision = TranscodeDecision.Decide(Client(), ".flac", Flac, 0);

        Assert.True(decision.CanDirectPlay);
        Assert.Null(decision.Transcode);
    }

    [Fact]
    public void AFormatTheClientDoesNotPlayIsTranscodedToTheFirstProfileTheServerMakes()
    {
        var decision = TranscodeDecision.Decide(Client(playsAs: "mp3"), ".flac", Flac, 0);

        Assert.False(decision.CanDirectPlay);
        Assert.Equal(["audio codec not supported"], decision.Reasons);
        Assert.Equal(new Transcode(StreamCodec.Opus, 160), decision.Transcode);
    }

    [Fact]
    public void ABitrateLimitTranscodesAFileThatWouldOtherwisePlayAndCapsTheTranscode()
    {
        var decision = TranscodeDecision.Decide(Client(maxAudioBitrate: 128_000), ".flac", Flac, 0);

        Assert.False(decision.CanDirectPlay);
        Assert.Equal(["audio bitrate not supported"], decision.Reasons);
        Assert.Equal(new Transcode(StreamCodec.Opus, 128), decision.Transcode);
    }

    [Fact]
    public void TheAccountsLimitCountsWhenItIsLowerThanTheClients()
    {
        var decision = TranscodeDecision.Decide(Client(maxAudioBitrate: 256_000), ".flac", Flac, accountMaxKilobitsPerSecond: 96);

        Assert.Equal(new Transcode(StreamCodec.Opus, 96), decision.Transcode);
    }

    [Fact]
    public void ALimitBelowWhatTheServerMakesIsAnErrorNotAHigherRate()
    {
        var decision = TranscodeDecision.Decide(Client(maxAudioBitrate: 16_000), ".flac", Flac, 0);

        Assert.Null(decision.Transcode);
        Assert.NotNull(decision.ErrorReason);
    }

    [Fact]
    public void AFileNothingProbedCannotBeShownWithinALimit()
    {
        Assert.False(TranscodeDecision.Decide(Client(maxAudioBitrate: 1_000_000), ".flac", null, 0).CanDirectPlay);
        Assert.True(TranscodeDecision.Decide(Client(), ".flac", null, 0).CanDirectPlay);
    }

    [Fact]
    public void AClientWithNoProfileTheServerMakesGetsAnError()
    {
        var client = new ClientProfile { TranscodingProfiles = [new() { Container = "flac", AudioCodec = "flac", Protocol = "http" }] };

        var decision = TranscodeDecision.Decide(client, ".flac", Flac, 0);

        Assert.Null(decision.Transcode);
        Assert.NotNull(decision.ErrorReason);
    }

    [Theory]
    [InlineData("opus-160", StreamCodec.Opus, 160)]
    [InlineData("MP3-32", StreamCodec.Mp3, 32)]
    public void ParamsReadBackAsTheyWereGiven(string text, StreamCodec codec, int kilobits) =>
        Assert.Equal(new Transcode(codec, kilobits), TranscodeDecision.FromParams(text));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("opus")]
    [InlineData("opus-9")]
    [InlineData("opus-321")]
    [InlineData("opus--5")]
    [InlineData("flac-128")]
    [InlineData("7-128")]
    public void ParamsNobodyGaveAreRefused(string? text) => Assert.Null(TranscodeDecision.FromParams(text));
}
