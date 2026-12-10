using System.Text;
using Fonoteca.Acquisition.Download;
using Fonoteca.Sdk.Downloads;

namespace Fonoteca.Acquisition.Tests;

public sealed class LayoutTests
{
    private static OfferedTrack Track(string title, int disc = 1, int position = 3) =>
        new("t", disc, position, title, null, null, null, null, null, true);

    [Theory]
    [InlineData("AC/DC", "AC_DC")]
    [InlineData("What?", "What_")]
    [InlineData("Dots...", "Dots")]
    [InlineData("  spaced  ", "spaced")]
    [InlineData("..", "Unknown Album")]
    [InlineData("", "Unknown Album")]
    public void AFolderNameHoldsNothingAFileSystemForbids(string title, string expected) =>
        Assert.Equal(expected, AlbumLayout.AlbumFolder(Albums1.Abbey with { Title = title }));

    [Fact]
    public void ANameIsCutToBytesNotCharacters()
    {
        var name = AlbumLayout.TrackFile(Track(new string('漢', 96)), 1, "flac");

        Assert.True(Encoding.UTF8.GetByteCount(name) <= 200);
        Assert.StartsWith("03 漢", name, StringComparison.Ordinal);
        Assert.EndsWith(".flac", name, StringComparison.Ordinal);
    }

    [Fact]
    public void TheDiscShowsOnlyWhereThereIsMoreThanOne()
    {
        Assert.Equal("03 Song.flac", AlbumLayout.TrackFile(Track("Song"), 1, "flac"));
        Assert.Equal("2-03 Song.flac", AlbumLayout.TrackFile(Track("Song", disc: 2), 2, "flac"));
    }

    [Theory]
    [InlineData("FLAC", "flac")]
    [InlineData(".mp3", "mp3")]
    [InlineData("exe", null)]
    [InlineData(null, null)]
    public void OnlyAudioExtensionsAreTaken(string? extension, string? expected) =>
        Assert.Equal(expected, AlbumLayout.AudioExtension(extension));
}
