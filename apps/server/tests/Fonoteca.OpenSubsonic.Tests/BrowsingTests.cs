using System.Text.Json;
using System.Xml.Linq;
using Fonoteca.Library.Browsing;

namespace Fonoteca.OpenSubsonic.Tests;

public sealed class BrowsingTests
{
    private static readonly XNamespace Subsonic = "http://subsonic.org/restapi";

    private const string SignedIn = SurfaceUnderTest.SignedIn;

    [Fact]
    public async Task MusicFoldersAreTheRoots()
    {
        await using var surface = await SurfaceUnderTest.StartAsync();

        var response = await surface.GetJsonAsync("getMusicFolders", SignedIn);

        var folders = response.GetProperty("musicFolders").GetProperty("musicFolder");
        Assert.Equal(["Music", "More"], Strings(folders, "name"));
        Assert.Equal(1, folders[0].GetProperty("id").GetInt32());
    }

    [Fact]
    public async Task IndexesListTopFoldersByLetterAndLooseSongs()
    {
        await using var surface = await SurfaceUnderTest.StartAsync();

        var indexes = (await surface.GetJsonAsync("getIndexes", SignedIn)).GetProperty("indexes");

        Assert.Equal("The El La Los Las Le Les Os As O A", indexes.GetProperty("ignoredArticles").GetString());
        Assert.Equal(1_700_000_000_000, indexes.GetProperty("lastModified").GetInt64());
        var index = Assert.Single(indexes.GetProperty("index").EnumerateArray());
        Assert.Equal("B", index.GetProperty("name").GetString());
        var artist = Assert.Single(index.GetProperty("artist").EnumerateArray());
        Assert.Equal("fo-1", artist.GetProperty("id").GetString());
        Assert.Equal("fo-1", artist.GetProperty("coverArt").GetString());
        var loose = Assert.Single(indexes.GetProperty("child").EnumerateArray());
        Assert.Equal("so-2", loose.GetProperty("id").GetString());
        Assert.False(loose.TryGetProperty("parent", out _));
        Assert.False(loose.TryGetProperty("coverArt", out _));
    }

    [Theory]
    [InlineData("1700000000000", false)]
    [InlineData("1800000000000", false)]
    [InlineData("1699999999999", true)]
    [InlineData("-5", true)]
    [InlineData("yesterday", true)]
    [InlineData("", true)]
    public async Task IndexesAreSentOnlyWhereTheyChangedSinceTheGivenTime(string since, bool isSent)
    {
        await using var surface = await SurfaceUnderTest.StartAsync();

        var response = await surface.GetJsonAsync("getIndexes", $"{SignedIn}&ifModifiedSince={since}");

        var indexes = response.GetProperty("indexes");
        Assert.Equal(isSent, indexes.TryGetProperty("index", out _));
        Assert.Equal(1_700_000_000_000, indexes.GetProperty("lastModified").GetInt64());
    }

    [Theory]
    [InlineData("getIndexes")]
    [InlineData("getArtists")]
    public async Task ARootIsPassedOnOnlyWhereItExists(string method)
    {
        var library = new SampleLibrary();
        await using var surface = await SurfaceUnderTest.StartAsync(library: library);

        await surface.GetJsonAsync(method, SignedIn);
        await surface.GetJsonAsync(method, $"{SignedIn}&musicFolderId=2");
        foreach (var unknown in new[] { "3", "-1", "music" })
        {
            var response = await surface.GetJsonAsync(method, $"{SignedIn}&musicFolderId={unknown}");
            Assert.Equal(70, ErrorCode(response));
        }

        Assert.Equal([MusicScope.Everything, new([2])], library.AskedScopes);
    }

    [Fact]
    public async Task ADirectoryHoldsItsFoldersThenItsSongs()
    {
        await using var surface = await SurfaceUnderTest.StartAsync();

        var artist = (await surface.GetJsonAsync("getMusicDirectory", $"{SignedIn}&id=fo-1")).GetProperty("directory");
        var album = (await surface.GetJsonAsync("getMusicDirectory", $"{SignedIn}&id=fo-2")).GetProperty("directory");

        Assert.False(artist.TryGetProperty("parent", out _));
        Assert.Equal(["fo-2", "so-2"], Strings(artist.GetProperty("child"), "id"));
        var folder = artist.GetProperty("child")[0];
        Assert.False(folder.TryGetProperty("coverArt", out _));
        Assert.True(folder.GetProperty("isDir").GetBoolean());
        Assert.Equal("Revolver", folder.GetProperty("title").GetString());
        Assert.Equal("fo-1", folder.GetProperty("parent").GetString());
        Assert.Equal("fo-1", album.GetProperty("parent").GetString());
        var song = Assert.Single(album.GetProperty("child").EnumerateArray());
        Assert.False(song.GetProperty("isDir").GetBoolean());
        Assert.Equal("fo-2", song.GetProperty("parent").GetString());
    }

    [Fact]
    public async Task ArtistsAreIndexedWithTheirAlbumCount()
    {
        await using var surface = await SurfaceUnderTest.StartAsync();

        var artists = (await surface.GetJsonAsync("getArtists", SignedIn)).GetProperty("artists");

        Assert.Equal("The El La Los Las Le Les Os As O A", artists.GetProperty("ignoredArticles").GetString());
        var index = Assert.Single(artists.GetProperty("index").EnumerateArray());
        Assert.Equal("B", index.GetProperty("name").GetString());
        var artist = Assert.Single(index.GetProperty("artist").EnumerateArray());
        Assert.Equal(1, artist.GetProperty("albumCount").GetInt32());
        Assert.False(artist.TryGetProperty("coverArt", out _));
    }

    [Fact]
    public async Task AnArtistComesWithAlbums()
    {
        await using var surface = await SurfaceUnderTest.StartAsync();

        var artist = (await surface.GetJsonAsync("getArtist", $"{SignedIn}&id=ar-1")).GetProperty("artist");

        Assert.Equal("The Beatles", artist.GetProperty("name").GetString());
        Assert.Equal(1, artist.GetProperty("albumCount").GetInt32());
        Assert.Equal(["albumartist"], artist.GetProperty("roles").EnumerateArray().Select(role => role.GetString()));
        var album = Assert.Single(artist.GetProperty("album").EnumerateArray());
        Assert.Equal("al-1", album.GetProperty("coverArt").GetString());
        Assert.Equal(160, album.GetProperty("duration").GetInt32());
        Assert.Equal(8, album.GetProperty("releaseDate").GetProperty("month").GetInt32());
        Assert.Equal("Parlophone", album.GetProperty("recordLabels")[0].GetProperty("name").GetString());
        Assert.Equal(5, album.GetProperty("originalReleaseDate").GetProperty("day").GetInt32());
        Assert.Equal("explicit", album.GetProperty("explicitStatus").GetString());
        Assert.False(album.TryGetProperty("song", out _));
    }

    [Fact]
    public async Task AnAlbumComesWithItsSongs()
    {
        await using var surface = await SurfaceUnderTest.StartAsync();

        var album = (await surface.GetJsonAsync("getAlbum", $"{SignedIn}&id=al-1")).GetProperty("album");

        Assert.Equal("Revolver", album.GetProperty("name").GetString());
        Assert.Equal(1, album.GetProperty("songCount").GetInt32());
        Assert.Equal("Rock", album.GetProperty("genre").GetString());
        Assert.Equal("Side one", album.GetProperty("discTitles")[0].GetProperty("title").GetString());
        Assert.Equal("so-1", Assert.Single(album.GetProperty("song").EnumerateArray()).GetProperty("id").GetString());
    }

    [Fact]
    public async Task ASongCarriesWhatTheLibraryKnows()
    {
        await using var surface = await SurfaceUnderTest.StartAsync();

        var song = (await surface.GetJsonAsync("getSong", $"{SignedIn}&id=so-1")).GetProperty("song");

        Assert.Equal("music", song.GetProperty("type").GetString());
        Assert.Equal("song", song.GetProperty("mediaType").GetString());
        Assert.Equal(5_000_000_000, song.GetProperty("size").GetInt64());
        Assert.Equal(160, song.GetProperty("duration").GetInt32());
        Assert.Equal(900, song.GetProperty("bitRate").GetInt32());
        Assert.Equal("al-1", song.GetProperty("albumId").GetString());
        Assert.Equal("so-1", song.GetProperty("coverArt").GetString());
        Assert.Equal("Rock", song.GetProperty("genre").GetString());
        Assert.Equal(["Rock", "Pop"], Strings(song.GetProperty("genres"), "name"));
        Assert.Equal("The Beatles", song.GetProperty("displayArtist").GetString());
        Assert.Equal("The Beatles", song.GetProperty("displayAlbumArtist").GetString());
        Assert.Equal("George Harrison", song.GetProperty("displayComposer").GetString());
        var contributor = song.GetProperty("contributors")[0];
        Assert.Equal("bass", contributor.GetProperty("subRole").GetString());
        Assert.Equal("Paul McCartney", contributor.GetProperty("artist").GetProperty("name").GetString());
        Assert.Equal(-6.5, song.GetProperty("replayGain").GetProperty("trackGain").GetDouble());
        Assert.Equal(4, song.GetProperty("movements")[0].GetProperty("count").GetInt32());
        Assert.Equal("clean", song.GetProperty("explicitStatus").GetString());
        Assert.Equal("mb-song", song.GetProperty("musicBrainzId").GetString());
        Assert.Equal(0.99, song.GetProperty("replayGain").GetProperty("albumPeak").GetDouble());
        Assert.Equal(1, song.GetProperty("track").GetInt32());
        Assert.Equal(2, song.GetProperty("discNumber").GetInt32());
    }

    [Fact]
    public async Task ASupportedFieldIsSentEmptyWhereNothingIsKnown()
    {
        await using var surface = await SurfaceUnderTest.StartAsync();

        var indexes = (await surface.GetJsonAsync("getIndexes", SignedIn)).GetProperty("indexes");
        var directory = (await surface.GetJsonAsync("getMusicDirectory", $"{SignedIn}&id=fo-1"))
            .GetProperty("directory");
        var artist = (await surface.GetJsonAsync("getArtist", $"{SignedIn}&id=ar-bare")).GetProperty("artist");

        foreach (var child in new[] { indexes.GetProperty("child")[0], directory.GetProperty("child")[0] })
        {
            foreach (var text in new[]
                     {
                         "comment", "sortName", "musicBrainzId", "displayArtist", "displayAlbumArtist",
                         "displayComposer", "explicitStatus",
                     })
            {
                Assert.Equal(string.Empty, child.GetProperty(text).GetString());
            }

            foreach (var number in new[] { "bpm", "bitDepth", "samplingRate", "channelCount" })
            {
                Assert.Equal(0, child.GetProperty(number).GetInt32());
            }

            foreach (var list in new[]
                     {
                         "isrc", "genres", "artists", "albumArtists", "contributors", "moods", "works", "movements",
                         "groupings",
                     })
            {
                Assert.Empty(child.GetProperty(list).EnumerateArray());
            }

            Assert.Empty(child.GetProperty("replayGain").EnumerateObject());
            Assert.True(child.TryGetProperty("mediaType", out _));
            Assert.False(child.TryGetProperty("playCount", out _));
        }

        Assert.Equal(string.Empty, artist.GetProperty("musicBrainzId").GetString());
        Assert.Equal(string.Empty, artist.GetProperty("sortName").GetString());
        Assert.Equal(string.Empty, artist.GetProperty("disambiguation").GetString());
        AssertFields(artist.GetProperty("album")[0], """
            {"version":"","sortName":"","musicBrainzId":"","displayArtist":"","explicitStatus":"",
             "isCompilation":false,"releaseDate":{},"originalReleaseDate":{}}
            """);
        Assert.False(artist.GetProperty("album")[0].TryGetProperty("coverArt", out _));
    }

    [Fact]
    public async Task EveryFieldOfAnArtistAnAlbumAndASongArrives()
    {
        await using var surface = await SurfaceUnderTest.StartAsync();

        var artist = (await surface.GetJsonAsync("getArtist", $"{SignedIn}&id=ar-1")).GetProperty("artist");
        var album = artist.GetProperty("album")[0];
        var song = (await surface.GetJsonAsync("getSong", $"{SignedIn}&id=so-1")).GetProperty("song");
        var folder = (await surface.GetJsonAsync("getMusicDirectory", $"{SignedIn}&id=fo-1"))
            .GetProperty("directory").GetProperty("child")[0];

        AssertFields(artist, """{"sortName":"Beatles, The","disambiguation":"UK band","musicBrainzId":"mb-artist"}""");
        AssertFields(album, """
            {"artist":"The Beatles","displayArtist":"The Beatles","artistId":"ar-1",
             "artists":[{"id":"ar-1","name":"The Beatles"}],"year":1966,"version":"Mono","sortName":"revolver",
             "moods":["bright"],"releaseTypes":["Album"],"isCompilation":true,"musicBrainzId":"mb-album"}
            """);
        AssertFields(song, """
            {"album":"Revolver","artist":"The Beatles","artistId":"ar-1","path":"The Beatles/Revolver/01 Taxman.flac",
             "suffix":"flac","contentType":"audio/flac","bitDepth":16,"samplingRate":44100,"channelCount":2,
             "year":1966,"bpm":132,"comment":"mono","sortName":"taxman","moods":["wry"],"groupings":["side one"],
             "isrc":["GBAYE0601498"],"works":[{"name":"Taxman","musicBrainzId":"mb-work"}],
             "created":"2026-01-02T03:04:05+00:00"}
            """);
        AssertFields(folder, """{"name":"Revolver","created":"2026-01-02T03:04:05+00:00"}""");
    }

    [Fact]
    public async Task GenresCarryTheirCounts()
    {
        await using var surface = await SurfaceUnderTest.StartAsync();

        var json = await surface.GetJsonAsync("getGenres", SignedIn);
        var xml = XDocument.Parse(await surface.GetAsync($"/rest/getGenres.view?{SignedIn}"));

        var genre = json.GetProperty("genres").GetProperty("genre")[0];
        Assert.Equal("Rock", genre.GetProperty("value").GetString());
        var element = xml.Root!.Element(Subsonic + "genres")!.Element(Subsonic + "genre")!;
        Assert.Equal("Rock", element.Value);
        Assert.Equal("12", element.Attribute("songCount")!.Value);
        Assert.Equal("2", element.Attribute("albumCount")!.Value);
    }

    [Theory]
    [InlineData("getMusicDirectory")]
    [InlineData("getArtist")]
    [InlineData("getAlbum")]
    [InlineData("getSong")]
    public async Task AnIdIsRequiredAndHasToExist(string method)
    {
        await using var surface = await SurfaceUnderTest.StartAsync();

        Assert.Equal(10, ErrorCode(await surface.GetJsonAsync(method, SignedIn)));
        Assert.Equal(70, ErrorCode(await surface.GetJsonAsync(method, $"{SignedIn}&id=nothing")));
    }

    [Theory]
    [InlineData("getMusicFolders")]
    [InlineData("getIndexes")]
    [InlineData("getMusicDirectory")]
    [InlineData("getArtists")]
    [InlineData("getArtist")]
    [InlineData("getAlbum")]
    [InlineData("getSong")]
    [InlineData("getGenres")]
    public async Task BrowsingNeedsAnAccount(string method)
    {
        await using var surface = await SurfaceUnderTest.StartAsync();

        var wrongPassword = $"u={SurfaceUnderTest.Username}&p=wrong&{SurfaceUnderTest.Common}";
        var response = await surface.GetJsonAsync(method, $"{wrongPassword}&id=so-1");

        Assert.Equal(40, ErrorCode(response));
    }

    private static void AssertFields(JsonElement actual, string expected)
    {
        foreach (var field in JsonDocument.Parse(expected).RootElement.EnumerateObject())
        {
            var value = actual.GetProperty(field.Name);
            Assert.True(
                JsonElement.DeepEquals(field.Value, value),
                $"{field.Name}: expected {field.Value.GetRawText()}, got {value.GetRawText()}");
        }
    }

    private static int ErrorCode(JsonElement response) => response.GetProperty("error").GetProperty("code").GetInt32();

    private static IEnumerable<string?> Strings(JsonElement array, string field) =>
        array.EnumerateArray().Select(item => item.GetProperty(field).GetString());
}
