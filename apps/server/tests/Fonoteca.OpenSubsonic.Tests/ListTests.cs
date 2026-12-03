using System.Text.Json;
using System.Xml.Linq;
using Fonoteca.Library.Browsing;
using Fonoteca.Library.Lists;
using Fonoteca.Listening.Plays;
using Microsoft.Extensions.DependencyInjection;

namespace Fonoteca.OpenSubsonic.Tests;

public sealed class ListTests
{
    private static readonly XNamespace Subsonic = "http://subsonic.org/restapi";

    private const string SignedIn = SurfaceUnderTest.SignedIn;

    public static TheoryData<string, AlbumSelection> Selections => new()
    {
        { "type=random", new AlbumSelection.AtRandom() },
        { "type=newest", new AlbumSelection.NewestFirst() },
        { "type=alphabeticalByName", new AlbumSelection.ByName() },
        { "type=alphabeticalByArtist", new AlbumSelection.ByArtist() },
        { "type=byYear&fromYear=1990&toYear=1980", new AlbumSelection.InYears(1990, 1980) },
        { "type=byGenre&genre=Rock", new AlbumSelection.InGenre("Rock") },
    };

    [Theory]
    [MemberData(nameof(Selections))]
    public async Task AListTypeAsksForItsSelection(string arguments, AlbumSelection selection)
    {
        var library = new SampleLibrary();
        await using var surface = await SurfaceUnderTest.StartAsync(library: library);

        await surface.GetJsonAsync("getAlbumList2", $"{SignedIn}&{arguments}");

        var query = Assert.IsType<AlbumQuery>(Assert.Single(library.Queries));
        Assert.Equal(selection, query.Selection);
        Assert.Equal(
            (0, 10, MusicScope.Everything, false),
            (query.Offset, query.Count, query.Scope, query.ForFolderViews));
    }

    [Theory]
    [InlineData("starred")]
    [InlineData("highest")]
    [InlineData("frequent")]
    [InlineData("recent")]
    public async Task AListFromListeningKeepsItsOrder(string type)
    {
        string[] ids = ["al-2", "so-1", "al-1"];
        var listening = type switch
        {
            "starred" => new SampleListening { Hearted = ids },
            "highest" => new SampleListening { Rated = ids },
            "frequent" => new SampleListening { MostPlayed = ids },
            _ => new SampleListening { RecentlyPlayed = ids },
        };
        await using var surface = await SurfaceUnderTest.StartAsync(listening: listening);

        var list = await surface.GetJsonAsync("getAlbumList2", $"{SignedIn}&type={type}");

        Assert.Equal(["al-2", "al-1"], Ids(list.GetProperty("albumList2").GetProperty("album")));
    }

    [Theory]
    [InlineData("", 0, 10)]
    [InlineData("&size=25&offset=50", 50, 25)]
    [InlineData("&size=5000&offset=-1", 0, 500)]
    [InlineData("&size=-3", 0, 0)]
    [InlineData("&size=lots&offset=99999999999", 0, 10)]
    public async Task APageIsKeptWithinBounds(string arguments, int offset, int count)
    {
        var library = new SampleLibrary();
        await using var surface = await SurfaceUnderTest.StartAsync(library: library);

        await surface.GetJsonAsync("getAlbumList", $"{SignedIn}&type=newest{arguments}");

        var query = Assert.IsType<AlbumQuery>(Assert.Single(library.Queries));
        Assert.Equal((offset, count, true), (query.Offset, query.Count, query.ForFolderViews));
    }

    [Theory]
    [InlineData("getAlbumList", "", 10)]
    [InlineData("getAlbumList", "type=best", 0)]
    [InlineData("getAlbumList2", "type=byYear&fromYear=1990", 10)]
    [InlineData("getAlbumList2", "type=byYear&fromYear=then&toYear=1990", 0)]
    [InlineData("getAlbumList2", "type=byGenre", 10)]
    [InlineData("getAlbumList2", "type=newest&musicFolderId=9", 70)]
    [InlineData("getSongsByGenre", "", 10)]
    [InlineData("getRandomSongs", "musicFolderId=9", 70)]
    [InlineData("getStarred", "musicFolderId=9", 70)]
    public async Task ABadListRequestIsRefused(string method, string arguments, int code)
    {
        await using var surface = await SurfaceUnderTest.StartAsync();

        var response = await surface.GetJsonAsync(method, $"{SignedIn}&{arguments}");

        Assert.Equal(code, response.GetProperty("error").GetProperty("code").GetInt32());
    }

    [Fact]
    public async Task AFolderViewListNamesAnAlbumByItsFolder()
    {
        await using var surface = await SurfaceUnderTest.StartAsync();

        var response = await surface.GetJsonAsync("getAlbumList", $"{SignedIn}&type=newest");

        var album = Assert.Single(response.GetProperty("albumList").GetProperty("album").EnumerateArray());
        Assert.Equal("fo-2", album.GetProperty("id").GetString());
        Assert.Equal("fo-1", album.GetProperty("parent").GetString());
        Assert.True(album.GetProperty("isDir").GetBoolean());
        Assert.Equal("Revolver", album.GetProperty("title").GetString());
        Assert.Equal("The Beatles", album.GetProperty("artist").GetString());
        Assert.Equal("album", album.GetProperty("mediaType").GetString());
        Assert.Equal("al-1", album.GetProperty("coverArt").GetString());
        Assert.Equal(1, album.GetProperty("songCount").GetInt32());
        Assert.Equal(1966, album.GetProperty("year").GetInt32());
        Assert.Equal(0, album.GetProperty("bitDepth").GetInt32());
    }

    [Fact]
    public async Task RandomSongsPassTheirFiltersOn()
    {
        var library = new SampleLibrary();
        await using var surface = await SurfaceUnderTest.StartAsync(library: library);

        var response = await surface.GetJsonAsync(
            "getRandomSongs",
            $"{SignedIn}&size=3&genre=Rock&fromYear=1960&toYear=1970&musicFolderId=2");
        await surface.GetJsonAsync("getRandomSongs", $"{SignedIn}&genre=");

        Assert.Equal(["so-1"], Ids(response.GetProperty("randomSongs").GetProperty("song")));
        Assert.Equal(
            [
                new RandomSongQuery(3, new([2])) { Genre = "Rock", FromYear = 1960, ToYear = 1970 },
                new RandomSongQuery(10, MusicScope.Everything),
            ],
            library.Queries);
    }

    [Fact]
    public async Task SongsByGenreAreAskedForByThePage()
    {
        var library = new SampleLibrary();
        await using var surface = await SurfaceUnderTest.StartAsync(library: library);

        var response = await surface.GetJsonAsync(
            "getSongsByGenre",
            $"{SignedIn}&genre=Rock&count=900&offset=20&musicFolderId=1");

        Assert.Equal(["so-1"], Ids(response.GetProperty("songsByGenre").GetProperty("song")));
        Assert.Equal([new GenreSongQuery("Rock", 20, 500, new([1]))], library.Queries);
    }

    [Fact]
    public async Task NowPlayingListsTheSongsTheLibraryStillHolds()
    {
        var listening = new SampleListening
        {
            Playing =
            [
                new PlayingNow("ann", "so-1", SampleListening.Now.AddSeconds(-179), 1, "phone"),
                new PlayingNow("bob", "gone", SampleListening.Now, 2),
                new PlayingNow("cat", "so-1", SampleListening.Now.AddMinutes(1), 3),
            ],
        };
        await using var surface = await SurfaceUnderTest.StartAsync(listening: listening);

        var response = await surface.GetJsonAsync("getNowPlaying", SignedIn);

        var entries = response.GetProperty("nowPlaying").GetProperty("entry");
        Assert.Equal(["ann", "cat"], Strings(entries, "username"));
        Assert.Equal("so-1", entries[0].GetProperty("id").GetString());
        Assert.Equal(2, entries[0].GetProperty("minutesAgo").GetInt32());
        Assert.Equal("phone", entries[0].GetProperty("playerName").GetString());
        Assert.Equal(0, entries[1].GetProperty("minutesAgo").GetInt32());
        Assert.Equal(3, entries[1].GetProperty("playerId").GetInt32());
    }

    [Fact]
    public async Task StarredFollowsTheFolderViews()
    {
        var listening = new SampleListening { Hearted = ["so-2", "fo-2", "fo-1", "ar-1", "al-2"] };
        var library = new SampleLibrary();
        await using var surface = await SurfaceUnderTest.StartAsync(library: library, listening: listening);

        var starred = (await surface.GetJsonAsync("getStarred", $"{SignedIn}&musicFolderId=2"))
            .GetProperty("starred");

        Assert.Equal(["fo-1"], Ids(starred.GetProperty("artist")));
        Assert.Equal(["fo-2"], Ids(starred.GetProperty("album")));
        Assert.Equal(["so-2"], Ids(starred.GetProperty("song")));
        Assert.Equal([DaysAgo(2)], Starred(starred.GetProperty("artist")));
        Assert.Equal([DaysAgo(1)], Starred(starred.GetProperty("album")));
        Assert.Equal([DaysAgo(0)], Starred(starred.GetProperty("song")));
        Assert.Equal([new([2]), new([2])], library.AskedScopes);
        Assert.Equal(new([2]), Assert.IsType<AlbumQuery>(Assert.Single(library.Queries)).Scope);
    }

    [Fact]
    public async Task AnAlbumHeartedAsOneIsDatedInTheFolderViews()
    {
        var listening = new SampleListening { Hearted = ["so-2", "al-1"] };
        await using var surface = await SurfaceUnderTest.StartAsync(listening: listening);

        var starred = (await surface.GetJsonAsync("getStarred", SignedIn)).GetProperty("starred");

        Assert.Equal([DaysAgo(1)], Starred(starred.GetProperty("album")));
    }

    [Fact]
    public void TheSurfaceBringsItsOwnClock()
    {
        var services = new ServiceCollection().AddOpenSubsonic();

        Assert.Contains(services, service => service.ServiceType == typeof(TimeProvider));
    }

    [Fact]
    public async Task Starred2FollowsArtistsAndAlbums()
    {
        var library = new SampleLibrary();
        var listening = new SampleListening { Hearted = ["so-2", "fo-2", "al-2", "ar-1", "al-1", "so-1"] };
        await using var surface = await SurfaceUnderTest.StartAsync(library: library, listening: listening);

        var starred = (await surface.GetJsonAsync("getStarred2", $"{SignedIn}&musicFolderId=2"))
            .GetProperty("starred2");

        Assert.Equal(["ar-1"], Ids(starred.GetProperty("artist")));
        Assert.Equal(["al-2", "al-1"], Ids(starred.GetProperty("album")));
        Assert.Equal(["so-2", "so-1"], Ids(starred.GetProperty("song")));
        Assert.Equal([DaysAgo(3)], Starred(starred.GetProperty("artist")));
        Assert.Equal([DaysAgo(2), DaysAgo(4)], Starred(starred.GetProperty("album")));
        Assert.Equal([DaysAgo(0), DaysAgo(5)], Starred(starred.GetProperty("song")));
        Assert.Equal([new([2]), new([2])], library.AskedScopes);
        Assert.Equal(new([2]), Assert.IsType<AlbumQuery>(Assert.Single(library.Queries)).Scope);
    }

    [Theory]
    [InlineData("getAlbumList", "albumList", "type=newest", "album")]
    [InlineData("getAlbumList2", "albumList2", "type=newest", "album")]
    [InlineData("getRandomSongs", "randomSongs", "", "song")]
    [InlineData("getSongsByGenre", "songsByGenre", "genre=Rock", "song")]
    [InlineData("getStarred", "starred", "", "song")]
    [InlineData("getStarred2", "starred2", "", "song")]
    [InlineData("getNowPlaying", "nowPlaying", "", "entry")]
    public async Task AListIsWrittenAsXmlToo(string method, string payload, string arguments, string element)
    {
        var listening = new SampleListening
        {
            Hearted = ["so-1"],
            Playing = [new PlayingNow("ann", "so-1", SampleListening.Now, 1)],
        };
        await using var surface = await SurfaceUnderTest.StartAsync(listening: listening);

        var xml = XDocument.Parse(await surface.GetAsync($"/rest/{method}?{SignedIn}&{arguments}"));

        var list = xml.Root!.Element(Subsonic + payload)!;
        Assert.NotEmpty(list.Elements(Subsonic + element));
    }

    private static DateTimeOffset DaysAgo(int days) => SampleListening.Now.AddDays(-days);

    private static DateTimeOffset[] Starred(JsonElement array) =>
        array.EnumerateArray().Select(item => item.GetProperty("starred").GetDateTimeOffset()).ToArray();

    private static string[] Ids(JsonElement array) => Strings(array, "id");

    private static string[] Strings(JsonElement array, string property) =>
        array.EnumerateArray().Select(item => item.GetProperty(property).GetString()!).ToArray();
}
