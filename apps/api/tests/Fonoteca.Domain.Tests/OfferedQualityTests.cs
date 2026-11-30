using Fonoteca.Domain.Acquisition;

namespace Fonoteca.Domain.Tests;

public sealed class OfferedQualityTests
{
    [Fact]
    public void ALosslessClaimWithNoFiguresIsACd()
    {
        var quality = new OfferedQuality(Lossless: true).ToAudioQuality();

        Assert.Equal("flac", quality.Codec);
        Assert.Equal(16, quality.BitDepth);
        Assert.Equal(44_100, quality.SampleRateHz);
        Assert.Equal(2, quality.Channels);
        Assert.True(quality.IsLossless);
    }

    [Fact]
    public void AHiResClaimKeepsItsFigures()
    {
        var quality = new OfferedQuality(true, 24, 96_000).ToAudioQuality();

        Assert.Equal(24, quality.BitDepth);
        Assert.Equal(96_000, quality.SampleRateHz);
    }

    [Fact]
    public void ALossyClaimWithNoBitrateIsTheLowestTier()
    {
        var quality = new OfferedQuality(false).ToAudioQuality();

        Assert.Equal("unknown", quality.Codec);
        Assert.Equal(0, quality.BitrateBps);
        Assert.Null(quality.BitDepth);
        Assert.False(quality.IsLossless);
    }

    [Fact]
    public void ALossyBitrateIsReadInBitsPerSecond()
    {
        var quality = new OfferedQuality(false, Codec: "mp3", BitrateKbps: 320).ToAudioQuality();

        Assert.Equal("mp3", quality.Codec);
        Assert.Equal(320_000, quality.BitrateBps);
    }
}
