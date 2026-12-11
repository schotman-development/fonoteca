using Fonoteca.Acquisition.Download;
using Fonoteca.Acquisition.Upgrade;
using Fonoteca.Sdk.Downloads;

namespace Fonoteca.Acquisition.Tests;

public sealed class UpgradeRuleTests
{
    private static readonly HeldAlbum Mp3 = new("a1", "The Beatles", "Abbey Road", 1969, "MP3 320", HeldTier.Lossy, 2);
    private static readonly OfferedQuality Cd = new(true, 16, 44100);

    [Fact]
    public void LosslessIsBetterThanLossy() => Assert.True(UpgradeRule.IsUpgrade(Mp3, Cd, 2));

    [Fact]
    public void TheSameTierIsNoUpgrade()
    {
        Assert.False(UpgradeRule.IsUpgrade(Mp3 with { Tier = HeldTier.CdQuality }, Cd, 2));
        Assert.False(UpgradeRule.IsUpgrade(Mp3, new OfferedQuality(false, BitrateKbps: 320), 2));
    }

    [Theory]
    [InlineData(24, 44100.0)]
    [InlineData(16, 96000.0)]
    public void LosslessBeyondCdInDepthOrRateIsHiRes(int depth, double rate) =>
        Assert.Equal(HeldTier.HiRes, UpgradeRule.TierOf(new OfferedQuality(true, depth, rate)));

    [Fact]
    public void ALosslessClaimWithNoDepthIsHeldToCd() => Assert.Equal(HeldTier.CdQuality, UpgradeRule.TierOf(new OfferedQuality(true)));

    [Fact]
    public void FewerTracksThanHeldIsNoUpgradeBecauseTheOldFilesWouldBeArchived()
    {
        Assert.False(UpgradeRule.IsUpgrade(Mp3, Cd, 1));
        Assert.True(UpgradeRule.IsUpgrade(Mp3, Cd, 3));
    }

    [Fact]
    public void AnUnknownTrackCountIsNoUpgrade() => Assert.False(UpgradeRule.IsUpgrade(Mp3, Cd, null));

    [Fact]
    public void TheBestEditionOfTheSameAlbumIsTheMatchAndAnotherArtistsIsNot()
    {
        var results = new[]
        {
            new OfferedAlbumSummary("x", "Abbey Road", "Beatles Cover Band", 2000, 20, null, new OfferedQuality(true, 24, 96000)),
            new OfferedAlbumSummary("cd", "ABBEY ROAD", "the beatles", 1969, 17, null, Cd),
            new OfferedAlbumSummary("hi", "Abbey Road", "The Beatles", 2019, 17, null, new OfferedQuality(true, 24, 96000)),
        };

        Assert.Equal("hi", UpgradeRule.BestMatch(Mp3, results)!.Id);
        Assert.Null(UpgradeRule.BestMatch(Mp3 with { Artist = null }, results));
    }

    [Fact]
    public void TracksAreHeldByTitleOrByPlace()
    {
        var offered = new[]
        {
            new OfferedTrack("t1", 1, 1, "Come Together", null, null, null, null, null, true),
            new OfferedTrack("t2", 1, 2, "Something", null, null, null, null, null, true),
            new OfferedTrack("t3", 1, 3, "Oh! Darling", null, null, null, null, null, true),
        };
        var held = new[]
        {
            new HeldSong("COME TOGETHER", null, null, 1, "a.mp3"),
            new HeldSong("Something (Remastered)", 1, 2, 1, "b.mp3"),
        };

        Assert.Equal([true, true, false], HeldTracks.Mark(offered, held).Select(track => track.Held));
    }

    [Fact]
    public void ASizeIsEstimatedFromLengthsAndQualityAndNotWhereALengthIsMissing()
    {
        var tracks = new[]
        {
            new OfferedTrack("t1", 1, 1, "A", null, null, null, null, 60_000, true),
            new OfferedTrack("t2", 1, 2, "B", null, null, null, null, 60_000, true),
        };
        var album = Albums1.Abbey with { Quality = new OfferedQuality(true, 16, 44100), Tracks = tracks };

        Assert.Equal((long)(120 * 16 * 44100 * 2 / 8 * 0.6), SizeEstimate.Of(album, null));
        Assert.Equal((long)(60 * 16 * 44100 * 2 / 8 * 0.6), SizeEstimate.Of(album, ["t2"]));
        Assert.Equal(120 * 320 * 1000 / 8, SizeEstimate.Of(album with { Quality = new OfferedQuality(false, BitrateKbps: 320) }, null));
        Assert.Null(SizeEstimate.Of(album with { Tracks = [tracks[0] with { DurationMs = null }] }, null));
    }

    [Fact]
    public void TheTimeLeftFollowsTheSpeedOfThisRun()
    {
        Assert.Equal(30, Eta.SecondsLeft(10_000_000, 40_000_000, TimeSpan.FromSeconds(10)));
        Assert.Null(Eta.SecondsLeft(0, 40_000_000, TimeSpan.FromSeconds(10)));
        Assert.Null(Eta.SecondsLeft(40_000_000, 40_000_000, TimeSpan.FromSeconds(10)));
        Assert.Null(Eta.SecondsLeft(1, null, TimeSpan.FromSeconds(10)));
    }

    [Fact]
    public void TheNewAlbumIsFiledInTheFolderHoldingMostOfTheOldOne()
    {
        var songs = new[]
        {
            new HeldSong("A", null, 1, 1, "Beatles/Abbey Road/01 A.mp3"),
            new HeldSong("B", null, 2, 1, "Beatles/Abbey Road/02 B.mp3"),
            new HeldSong("C", null, 3, 1, "Beatles/Other/03 C.mp3"),
        };

        var replaced = ReplacedAlbum.From(Mp3, songs)!;

        Assert.Equal(("Beatles/Abbey Road", 1), (replaced.Folder, replaced.RootId));
        Assert.Equal(3, replaced.Files.Count);
        Assert.Null(ReplacedAlbum.From(Mp3, []));
    }
}
