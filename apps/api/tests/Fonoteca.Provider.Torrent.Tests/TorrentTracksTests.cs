namespace Fonoteca.Provider.Torrent.Tests;

public sealed class TorrentTracksTests
{
    private static TorrentFile File(string name) => new(name, 1);

    [Fact]
    public void OnlyAudioIsATrackAndIdsFollowSortedPaths()
    {
        var tracks = TorrentTracks.Of([File("A/02 b.flac"), File("A/cover.jpg"), File("A/01 a.flac"), File("A/info.txt")]);

        Assert.Equal(["t0", "t1"], tracks.Select(track => track.Id));
        Assert.Equal(["A/01 a.flac", "A/02 b.flac"], tracks.Select(track => track.Path));
        Assert.Equal([1, 2], tracks.Select(track => track.Position));
        Assert.Equal(["a", "b"], tracks.Select(track => track.Title));
    }

    [Fact]
    public void TheSameFilesInAnyOrderGiveTheSameIds()
    {
        var one = TorrentTracks.Of([File("A/02 b.flac"), File("A/01 a.flac")]);
        var other = TorrentTracks.Of([File("A/01 a.flac"), File("A/02 b.flac")]);

        Assert.Equal(one.Select(track => (track.Id, track.Path)), other.Select(track => (track.Id, track.Path)));
    }

    [Fact]
    public void DiscsComeFromFoldersAndFromDiscDashTrackNamesInPathOrder()
    {
        var tracks = TorrentTracks.Of([File("A/CD2/03 c.flac"), File("A/Disc 1/01 a.flac"), File("B/2-04 d.flac")]);

        Assert.Equal([(2, 3), (1, 1), (2, 4)], tracks.Select(track => (track.Disc, track.Position)));
    }

    [Fact]
    public void AFileWithNoNumberTakesItsPlaceInTheOrder()
    {
        var track = Assert.Single(TorrentTracks.Of([File("A/Intro.flac")]));

        Assert.Equal(1, track.Position);
        Assert.Equal("Intro", track.Title);
    }

    [Fact]
    public void BackslashesAreFoldedAndExtensionsAreLowerCased()
    {
        var track = Assert.Single(TorrentTracks.Of([File(@"A\01 a.FLAC")]));

        Assert.Equal("A/01 a.FLAC", track.Path);
        Assert.Equal("flac", track.Extension);
    }

    [Fact]
    public void NoTrackSitsBelowOneOrOnAPlaceAnotherHolds()
    {
        var tracks = TorrentTracks.Of([new("A/CD0/00 x.flac", 1), new("A/01 a.flac", 1), new("A/01 b.flac", 1)]);

        Assert.All(tracks, track => Assert.True(track.Disc >= 1 && track.Position >= 1));
        Assert.Equal(tracks.Count, tracks.Select(track => (track.Disc, track.Position)).Distinct().Count());
    }
}
