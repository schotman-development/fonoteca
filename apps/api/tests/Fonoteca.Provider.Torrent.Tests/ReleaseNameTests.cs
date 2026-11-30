namespace Fonoteca.Provider.Torrent.Tests;

public sealed class ReleaseNameTests
{
    [Theory]
    [InlineData("Miles Davis - Kind of Blue (1959) [FLAC]", "Miles Davis", "Kind of Blue", 1959)]
    [InlineData("Miles_Davis_-_Kind_of_Blue_[1959]_[FLAC]", "Miles Davis", "Kind of Blue", 1959)]
    [InlineData("Daft Punk - Random Access Memories (2013) [24-96 FLAC]", "Daft Punk", "Random Access Memories", 2013)]
    [InlineData("Pink Floyd - The Wall (Deluxe Edition) (2012)", "Pink Floyd", "The Wall (Deluxe Edition)", 2012)]
    [InlineData("Artist - Album - 2015 - FLAC", "Artist", "Album", 2015)]
    public void ArtistAlbumAndYearAreRead(string name, string artist, string album, int year)
    {
        var parsed = ReleaseName.Parse(name);

        Assert.Equal(artist, parsed.Artist);
        Assert.Equal(album, parsed.Album);
        Assert.Equal(year, parsed.Year);
    }

    [Fact]
    public void ANameWithNoSeparatorHasNoArtistAndKeepsItsWholeTitle()
    {
        var parsed = ReleaseName.Parse("Kind of Blue");

        Assert.Null(parsed.Artist);
        Assert.Equal("Kind of Blue", parsed.Album);
        Assert.Null(parsed.Year);
    }

    [Fact]
    public void ANameThatIsOnlyBracketsStillHasATitle()
    {
        Assert.Equal("[FLAC]", ReleaseName.Parse("[FLAC]").Album);
    }

    [Theory]
    [InlineData("A - B [FLAC]", true, null, null)]
    [InlineData("A - B [24bit 96kHz FLAC]", true, 24, 96_000.0)]
    [InlineData("A - B (1999) [WAV]", true, null, null)]
    public void LosslessIsClaimedOnlyWhereTheNameSaysSo(string name, bool lossless, int? bitDepth, double? rate)
    {
        var quality = ReleaseName.Parse(name).Quality;

        Assert.Equal(lossless, quality.Lossless);
        Assert.Equal(bitDepth, quality.BitDepth);
        Assert.Equal(rate, quality.SampleRateHz);
    }

    [Theory]
    [InlineData("A - B [MP3 320]", "mp3", 320)]
    [InlineData("A - B [MP3 V0]", "mp3", 245)]
    [InlineData("A - B (1999)", null, null)]
    public void EverythingNotNamedLosslessIsClaimedLossy(string name, string? codec, int? bitrate)
    {
        var quality = ReleaseName.Parse(name).Quality;

        Assert.False(quality.Lossless);
        Assert.Equal(codec, quality.Codec);
        Assert.Equal(bitrate, quality.BitrateKbps);
    }
}
