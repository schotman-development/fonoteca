using System.Reflection;
using Fonoteca.Provider.YouTube;

namespace Fonoteca.Provider.YouTube.Tests;

public sealed class YouTubeAlbumsTests
{
    internal static string Recorded(string name)
    {
        var assembly = Assembly.GetExecutingAssembly();
        var resource = assembly.GetManifestResourceNames().Single(found => found.EndsWith(name, StringComparison.Ordinal));
        using var reader = new StreamReader(assembly.GetManifestResourceStream(resource)!);

        return reader.ReadToEnd();
    }

    [Fact]
    public void ASearchYieldsTheBrowseIdsOfItsAlbums()
    {
        var ids = YouTubeAlbums.AlbumIds(Recorded("search.json"));

        Assert.Equal(3, ids.Count);
        Assert.All(ids, id => Assert.StartsWith("MPREb_", id, StringComparison.Ordinal));
    }

    [Fact]
    public void AnAlbumIsItsTitleItsTracksInOrderAndTheChannelMostOfThemCameFrom()
    {
        var album = YouTubeAlbums.Album("MPREb_91ZQ8xSb1dq", Recorded("album.json"))!;

        Assert.Equal("Kind Of Blue", album.Title);
        Assert.Equal("album", album.ReleaseType);
        Assert.Equal("Miles Davis", album.Artist);
        Assert.Equal(["Flamenco Sketches", "All Blues", "Blue In Green", "Freddie Freeloader", "So What"], album.Tracks.Select(track => track.Title));
        Assert.Equal([1, 2, 3, 4, 5], album.Tracks.Select(track => track.Position));
        Assert.All(album.Tracks, track => Assert.True(track.Available));
        Assert.NotNull(album.CoverUrl);
    }

    [Fact]
    public void ADeletedVideoIsATrackWithNoAudio()
    {
        var json = """{"title":"Album - X","entries":[{"id":"abc","title":"[Deleted video]"},{"id":"def","title":"Fine","channel":"Someone - Topic"}]}""";

        var album = YouTubeAlbums.Album("MPREb_x", json)!;

        Assert.False(album.Tracks[0].Available);
        Assert.True(album.Tracks[1].Available);
        Assert.Equal("Someone", album.Artist);
    }

    [Theory]
    [InlineData("../etc")]
    [InlineData("a b")]
    [InlineData("")]
    [InlineData("a/b")]
    [InlineData("abc\n")]
    public void AnIdThatCouldLeaveItsPlaceIsNotAnId(string id) => Assert.False(YouTubeAlbums.Id().IsMatch(id));

    [Fact]
    public void AnEntryWithAnUnsafeIdIsLeftOut()
    {
        var json = """{"title":"Album - X","entries":[{"id":"../../x","title":"Bad"},{"id":"ok-_1","title":"Good"}]}""";

        Assert.Equal(["ok-_1"], YouTubeAlbums.Album("MPREb_x", json)!.Tracks.Select(track => track.Id));
    }

    [Theory]
    [InlineData("")]
    [InlineData("hello")]
    [InlineData("{\"id\": \"x\", \"entries\": [{\"id\": \"a\"")]
    [InlineData("[1,2,3]")]
    [InlineData("""{"title":"Album - X","entries":"abc"}""")]
    public void OutputThatIsNotAnAlbumIsNoAlbumAndNotAnException(string output)
    {
        Assert.Null(YouTubeAlbums.Album("MPREb_x", output));
        Assert.Empty(YouTubeAlbums.AlbumIds(output));
    }
}
