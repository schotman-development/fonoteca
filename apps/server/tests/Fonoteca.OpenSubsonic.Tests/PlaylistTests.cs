using System.Text.Json;
using System.Xml.Linq;
using Fonoteca.Listening.Playlists;

namespace Fonoteca.OpenSubsonic.Tests;

public sealed class PlaylistTests
{
    private static readonly XNamespace Subsonic = "http://subsonic.org/restapi";

    private const string SignedIn = SurfaceUnderTest.SignedIn;

    private static readonly string AsOther = As(SurfaceUnderTest.Other);

    private static readonly string AsAdmin = As(SurfaceUnderTest.Admin);

    [Fact]
    public async Task ACreatedPlaylistIsAnsweredAndListed()
    {
        await using var surface = await SurfaceUnderTest.StartAsync();

        var created = (await surface.GetJsonAsync(
            "createPlaylist",
            $"{SignedIn}&name=Mix&songId=so-1&songId=so-2&songId=so-1")).GetProperty("playlist");
        var listed = Assert.Single(await ListAsync(surface, SignedIn));

        Assert.Equal(["so-1", "so-2", "so-1"], Entries(created));
        Assert.Equal("Mix", listed.GetProperty("name").GetString());
        Assert.Equal(SurfaceUnderTest.Username, listed.GetProperty("owner").GetString());
        Assert.False(listed.GetProperty("public").GetBoolean());
        Assert.False(listed.GetProperty("readonly").GetBoolean());
        Assert.Equal(string.Empty, listed.GetProperty("comment").GetString());
        Assert.Equal(3, listed.GetProperty("songCount").GetInt32());

        // Two plays of 159.6 s, and a song of unknown length.
        Assert.Equal(319, listed.GetProperty("duration").GetInt32());
        Assert.Equal(SamplePlaylists.Start, listed.GetProperty("created").GetDateTimeOffset());
        Assert.False(listed.TryGetProperty("entry", out _));
    }

    [Fact]
    public async Task APrivatePlaylistIsNobodyElses()
    {
        var playlists = Holding(new SamplePlaylists(), SurfaceUnderTest.Username);
        await using var surface = await SurfaceUnderTest.StartAsync(playlists: playlists);

        foreach (var caller in new[] { AsOther, AsAdmin })
        {
            Assert.Empty(await ListAsync(surface, caller));
            Assert.Equal(70, await CodeAsync(surface, "getPlaylist", $"{caller}&id=pl-1"));
            Assert.Equal(70, await CodeAsync(surface, "updatePlaylist", $"{caller}&playlistId=pl-1&name=x"));
            Assert.Equal(70, await CodeAsync(surface, "createPlaylist", $"{caller}&playlistId=pl-1"));
            Assert.Equal(70, await CodeAsync(surface, "deletePlaylist", $"{caller}&id=pl-1"));
        }

        Assert.Equal("Mine", Assert.Single(playlists.All).Name);
    }

    [Fact]
    public async Task APublicPlaylistIsReadByAllAndChangedByItsOwner()
    {
        var playlists = Holding(new SamplePlaylists(), SurfaceUnderTest.Username, isPublic: true);
        await using var surface = await SurfaceUnderTest.StartAsync(playlists: playlists);
        var before = Assert.Single(playlists.All);

        foreach (var caller in new[] { AsOther, AsAdmin })
        {
            Assert.True(Assert.Single(await ListAsync(surface, caller)).GetProperty("readonly").GetBoolean());
            Assert.Equal(["so-1", "so-2"], await SongsAsync(surface, caller));
            Assert.Equal(50, await CodeAsync(surface, "updatePlaylist", $"{caller}&playlistId=pl-1&name=x"));
            Assert.Equal(50, await CodeAsync(surface, "createPlaylist", $"{caller}&playlistId=pl-1"));
            Assert.Equal(50, await CodeAsync(surface, "deletePlaylist", $"{caller}&id=pl-1"));
        }

        Assert.Equal(before, Assert.Single(playlists.All));
    }

    [Fact]
    public async Task OnlyAnAdminListsWhatAnotherSees()
    {
        var playlists = Holding(new SamplePlaylists(), SurfaceUnderTest.Username);
        await using var surface = await SurfaceUnderTest.StartAsync(playlists: playlists);
        var theirs = $"&username={SurfaceUnderTest.Username}";

        var listed = Assert.Single(await ListAsync(surface, AsAdmin + theirs));

        Assert.True(listed.GetProperty("readonly").GetBoolean());
        Assert.Single(await ListAsync(surface, SignedIn + theirs));
        Assert.Equal(50, await CodeAsync(surface, "getPlaylists", AsOther + theirs));
    }

    [Theory]
    [InlineData("songIndexToRemove=0", "so-2,so-1")]
    [InlineData("songIndexToRemove=2&songIndexToRemove=0&songIndexToRemove=0", "so-2")]
    [InlineData("songIndexToRemove=-1&songIndexToRemove=3", "so-1,so-2,so-1")]
    [InlineData("songIdToAdd=so-2&songIdToAdd=so-2", "so-1,so-2,so-1,so-2,so-2")]
    [InlineData("songIndexToRemove=1&songIdToAdd=so-1", "so-1,so-1,so-1")]
    public async Task SongsAreRemovedByPositionThenAdded(string change, string left)
    {
        var playlists = Holding(new SamplePlaylists(), SurfaceUnderTest.Username, songs: ["so-1", "so-2", "so-1"]);
        await using var surface = await SurfaceUnderTest.StartAsync(playlists: playlists);

        await surface.GetJsonAsync("updatePlaylist", $"{SignedIn}&playlistId=pl-1&{change}");

        Assert.Equal(left.Split(','), await SongsAsync(surface, SignedIn));
    }

    [Fact]
    public async Task ASongTheLibraryLostIsKeptButNotShownOrCounted()
    {
        var library = new SampleLibrary();
        var playlists = Holding(new SamplePlaylists(), SurfaceUnderTest.Username, songs: ["gone", "so-1", "so-2"]);
        await using var surface = await SurfaceUnderTest.StartAsync(library: library, playlists: playlists);

        await surface.GetJsonAsync("updatePlaylist", $"{SignedIn}&playlistId=pl-1&songIndexToRemove=0");

        Assert.Equal(["gone", "so-2"], Assert.Single(playlists.All).SongIds);
        Assert.Equal(["so-2"], await SongsAsync(surface, SignedIn));
        Assert.Equal(1, Assert.Single(await ListAsync(surface, SignedIn)).GetProperty("songCount").GetInt32());
    }

    [Theory]
    [InlineData("name=New&comment=Hi&public=TRUE", "New", "Hi", true)]
    [InlineData("name=&comment=", "Mine", "", false)]
    [InlineData("public=False", "Mine", "Old", false)]
    public async Task FieldsChangeOnlyWhereGiven(string change, string name, string comment, bool isPublic)
    {
        var playlists = Holding(new SamplePlaylists(), SurfaceUnderTest.Username);
        await using var surface = await SurfaceUnderTest.StartAsync(playlists: playlists);

        await surface.GetJsonAsync("updatePlaylist", $"{SignedIn}&playlistId=pl-1&{change}");

        var saved = Assert.Single(playlists.All);
        Assert.Equal((name, comment, isPublic), (saved.Name, saved.Comment, saved.IsPublic));
        Assert.Equal(["so-1", "so-2"], saved.SongIds);
    }

    [Fact]
    public async Task CreatingOverAPlaylistReplacesItsSongsAndKeepsItsName()
    {
        var playlists = Holding(new SamplePlaylists(), SurfaceUnderTest.Username);
        await using var surface = await SurfaceUnderTest.StartAsync(playlists: playlists);

        var replaced = (await surface.GetJsonAsync(
            "createPlaylist",
            $"{SignedIn}&playlistId=pl-1&name=Other&songId=so-2")).GetProperty("playlist");

        Assert.Equal(["so-2"], Entries(replaced));
        Assert.Equal("Mine", replaced.GetProperty("name").GetString());
        Assert.Equal(SamplePlaylists.Start.AddMinutes(1), replaced.GetProperty("changed").GetDateTimeOffset());
    }

    [Fact]
    public async Task CreatingOverAPlaylistKeepsTheSongsItsOwnerCannotSee()
    {
        var playlists = Holding(new SamplePlaylists(), SurfaceUnderTest.Username, songs: ["so-1", "hidden", "so-2"]);
        await using var surface = await SurfaceUnderTest.StartAsync(playlists: playlists);

        await surface.GetJsonAsync("createPlaylist", $"{SignedIn}&playlistId=pl-1&songId=so-2");

        Assert.Equal(["so-2", "hidden"], Assert.Single(playlists.All).SongIds);
    }

    [Theory]
    [InlineData("createPlaylist", "songId=so-1", 10)]
    [InlineData("createPlaylist", "name=&songId=so-1", 10)]
    [InlineData("createPlaylist", "name=x&songId=so-1&songId=nope", 70)]
    [InlineData("createPlaylist", "name=x&songId=", 70)]
    [InlineData("createPlaylist", "playlistId=pl-1&songId=so-1&songId=nope", 70)]
    [InlineData("createPlaylist", "playlistId=pl-9", 70)]
    [InlineData("updatePlaylist", "name=x", 10)]
    [InlineData("updatePlaylist", "playlistId=pl-1&name=x&songIndexToRemove=0&songIdToAdd=nope", 70)]
    [InlineData("updatePlaylist", "playlistId=pl-1&name=x&public=yes", 0)]
    [InlineData("updatePlaylist", "playlistId=pl-1&name=x&public=", 0)]
    [InlineData("updatePlaylist", "playlistId=pl-1&name=x&public=true%20", 0)]
    [InlineData("updatePlaylist", "playlistId=pl-1&name=x&songIndexToRemove=0&songIndexToRemove=one", 0)]
    [InlineData("updatePlaylist", "playlistId=pl-1&songIndexToRemove=99999999999", 0)]
    [InlineData("deletePlaylist", "id=pl-9", 70)]
    [InlineData("deletePlaylist", "", 10)]
    [InlineData("getPlaylist", "", 10)]
    public async Task ARefusedRequestChangesNothing(string method, string arguments, int code)
    {
        var playlists = Holding(new SamplePlaylists(), SurfaceUnderTest.Username);
        await using var surface = await SurfaceUnderTest.StartAsync(playlists: playlists);
        var before = Assert.Single(playlists.All);

        Assert.Equal(code, await CodeAsync(surface, method, $"{SignedIn}&{arguments}"));

        Assert.Equal(before, Assert.Single(playlists.All));
    }

    [Fact]
    public async Task ADeletedPlaylistIsGone()
    {
        var playlists = Holding(new SamplePlaylists(), SurfaceUnderTest.Username);
        await using var surface = await SurfaceUnderTest.StartAsync(playlists: playlists);

        await surface.GetJsonAsync("deletePlaylist", $"{SignedIn}&id=pl-1");

        Assert.Empty(playlists.All);
        Assert.Equal(70, await CodeAsync(surface, "getPlaylist", $"{SignedIn}&id=pl-1"));
    }

    [Fact]
    public async Task APlaylistIsWrittenAsXmlWhateverItsTextHolds()
    {
        await using var surface = await SurfaceUnderTest.StartAsync();

        await surface.GetJsonAsync("createPlaylist", $"{SignedIn}&name=a%01%3Cb%3E%22&songId=so-1");
        var list = XDocument.Parse(await surface.GetAsync($"/rest/getPlaylists?{SignedIn}"));
        var one = XDocument.Parse(await surface.GetAsync($"/rest/getPlaylist?{SignedIn}&id=pl-1"));

        var playlist = list.Root!.Element(Subsonic + "playlists")!.Element(Subsonic + "playlist")!;
        Assert.Equal("a<b>\"", playlist.Attribute("name")!.Value);
        Assert.Single(one.Root!.Element(Subsonic + "playlist")!.Elements(Subsonic + "entry"));
    }

    [Fact]
    public async Task OwnershipMindsTheCaseOfAName()
    {
        var playlists = Holding(new SamplePlaylists(), "Joe");
        await using var surface = await SurfaceUnderTest.StartAsync(playlists: playlists);

        Assert.Equal(70, await CodeAsync(surface, "getPlaylist", $"{SignedIn}&id=pl-1"));
    }

    private static string As(string username) =>
        $"u={username}&p={SurfaceUnderTest.Password}&{SurfaceUnderTest.Common}";

    private static SamplePlaylists Holding(
        SamplePlaylists playlists,
        string owner,
        bool isPublic = false,
        string[]? songs = null)
    {
        playlists.AddAsync(owner, "Mine", songs ?? ["so-1", "so-2"], CancellationToken.None);
        playlists.All[0] = playlists.All[0] with { Comment = "Old", IsPublic = isPublic };
        return playlists;
    }

    private static async Task<JsonElement[]> ListAsync(SurfaceUnderTest surface, string query)
    {
        var response = await surface.GetJsonAsync("getPlaylists", query);
        return response.GetProperty("playlists").GetProperty("playlist").EnumerateArray().ToArray();
    }

    private static async Task<string[]> SongsAsync(SurfaceUnderTest surface, string caller) =>
        Entries((await surface.GetJsonAsync("getPlaylist", $"{caller}&id=pl-1")).GetProperty("playlist"));

    private static string[] Entries(JsonElement playlist) =>
        playlist.GetProperty("entry").EnumerateArray().Select(song => song.GetProperty("id").GetString()!).ToArray();

    private static async Task<int> CodeAsync(SurfaceUnderTest surface, string method, string query) =>
        (await surface.GetJsonAsync(method, query)).GetProperty("error").GetProperty("code").GetInt32();
}
