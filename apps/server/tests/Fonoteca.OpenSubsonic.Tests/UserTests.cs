using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Fonoteca.Listening.Accounts;
using Fonoteca.Listening.Plays;
using static Fonoteca.OpenSubsonic.Tests.SurfaceUnderTest;

namespace Fonoteca.OpenSubsonic.Tests;

/// <summary>User management, and what the roles, folders and limit of an account do elsewhere.</summary>
public sealed class UserTests
{
    private const string AsAdmin = $"u={Admin}&p={Password}&{Common}";

    private static CancellationToken Stop => TestContext.Current.CancellationToken;

    private static int ErrorOf(JsonElement response) => response.GetProperty("error").GetProperty("code").GetInt32();

    private static bool IsOk(JsonElement response) => response.GetProperty("status").GetString() == "ok";

    [Fact]
    public async Task AUserIsShownWithRolesAndFolders()
    {
        var users = new SampleAccounts().With(
            Username,
            account => account with
            {
                Roles = AccountRoles.Stream,
                Email = "joe@example.org",
                MaximumBitRateKbps = 128,
                MusicRootIds = [2],
            });
        await using var surface = await StartAsync(users: users);

        var user = (await surface.GetJsonAsync("getUser", $"{SignedIn}&username={Username}")).GetProperty("user");

        Assert.True(JsonNode.DeepEquals(
            JsonNode.Parse(
                """
                {"username":"joe","email":"joe@example.org","scrobblingEnabled":true,"maxBitRate":128,
                 "adminRole":false,"settingsRole":false,"downloadRole":false,"uploadRole":false,
                 "playlistRole":true,"coverArtRole":false,"commentRole":false,"podcastRole":false,
                 "streamRole":true,"jukeboxRole":false,"shareRole":false,"videoConversionRole":false,
                 "folder":[2]}
                """),
            JsonNode.Parse(user.GetRawText())));
    }

    [Fact]
    public async Task OnlyAnAdminReadsOthers()
    {
        await using var surface = await StartAsync();

        Assert.Equal(50, ErrorOf(await surface.GetJsonAsync("getUser", $"{SignedIn}&username={Other}")));
        Assert.Equal(50, ErrorOf(await surface.GetJsonAsync("getUser", $"{SignedIn}&username=nobody")));
        Assert.Equal(50, ErrorOf(await surface.GetJsonAsync("getUsers", SignedIn)));
        Assert.Equal(70, ErrorOf(await surface.GetJsonAsync("getUser", $"{AsAdmin}&username=nobody")));
        var all = await surface.GetJsonAsync("getUsers", AsAdmin);
        Assert.Equal(3, all.GetProperty("users").GetProperty("user").GetArrayLength());
    }

    [Theory]
    [InlineData("createUser", "username=new&password=x&email=a@b")]
    [InlineData("updateUser", "username=ann&adminRole=true")]
    [InlineData("updateUser", "username=joe&adminRole=true")]
    [InlineData("deleteUser", "username=ann")]
    [InlineData("changePassword", "username=ann&password=x")]
    public async Task WhatTakesAnAdminChangesNothingWithoutOne(string method, string arguments)
    {
        var users = new SampleAccounts();
        var before = users.All.ToList();
        await using var surface = await StartAsync(users: users);

        Assert.Equal(50, ErrorOf(await surface.GetJsonAsync(method, $"{SignedIn}&{arguments}")));
        Assert.Equal(before, users.All);
        Assert.Empty(users.Passwords);
    }

    [Theory]
    [InlineData("createUser", "username=a%00b&password=x&email=a@b")]
    [InlineData("createUser", "username=new&password=a%00b&email=a@b")]
    [InlineData("changePassword", "username=ann&password=a%00b")]
    [InlineData("createPlaylist", "name=a%00b")]
    public async Task TextWithANulIsRefusedAndChangesNothing(string method, string arguments)
    {
        var users = new SampleAccounts();
        var before = users.All.ToList();
        await using var surface = await StartAsync(users: users);

        var response = await surface.GetJsonAsync(method, $"{AsAdmin}&{arguments}");

        Assert.False(IsOk(response));
        Assert.DoesNotContain("Internal", response.GetProperty("error").GetProperty("message").GetString());
        Assert.Equal(before, users.All);
        Assert.Empty(users.Passwords);
    }

    [Fact]
    public async Task AUsernameOfAHundredCharactersIsTheMostThatIsTaken()
    {
        var users = new SampleAccounts();
        await using var surface = await StartAsync(users: users);

        Assert.True(IsOk(await surface.GetJsonAsync(
            "createUser", $"{AsAdmin}&username={new string('a', 100)}&password=x&email=a@b")));
        Assert.False(IsOk(await surface.GetJsonAsync(
            "createUser", $"{AsAdmin}&username={new string('b', 101)}&password=x&email=a@b")));

        // A character is a character, however many UTF-16 units it takes.
        Assert.True(IsOk(await surface.GetJsonAsync(
            "createUser", $"{AsAdmin}&username={string.Concat(Enumerable.Repeat("%F0%9F%98%80", 100))}&password=x&email=a@b")));
        Assert.DoesNotContain(users.All, account => account.Username.EnumerateRunes().Count() > 100);
    }

    [Fact]
    public async Task ANewUserHasTheSpecsDefaults()
    {
        var users = new SampleAccounts();
        await using var surface = await StartAsync(users: users);

        Assert.True(IsOk(await surface.GetJsonAsync(
            "createUser", $"{AsAdmin}&username=new&password=enc:736573&email=a@b")));

        Assert.Equal(
            new Account("new") { Roles = AccountRoles.Settings | AccountRoles.Stream, Email = "a@b" },
            users.All[^1]);
        Assert.Equal("ses", users.Passwords["new"]);
    }

    [Fact]
    public async Task ANewUserIsWhatTheRequestSays()
    {
        var users = new SampleAccounts();
        await using var surface = await StartAsync(users: users);

        Assert.True(IsOk(await surface.GetJsonAsync(
            "createUser",
            $"{AsAdmin}&username=new&password=x&email=a@b&streamRole=false&commentRole=TRUE&maxBitRate=96"
            + "&musicFolderId=2&jukeboxRole=true")));

        var added = users.All[^1];
        Assert.Equal(AccountRoles.Settings | AccountRoles.Comment, added.Roles);
        Assert.Equal(96, added.MaximumBitRateKbps);
        Assert.Equal([2], added.MusicRootIds!);
    }

    [Theory]
    [InlineData("password=x&email=a@b", 10)]
    [InlineData("username=new&email=a@b", 10)]
    [InlineData("username=new&password=x", 10)]
    [InlineData("username=new&password=enc:&email=a@b", 10)]
    [InlineData("username=new&password=x&email=a@b&adminRole=yes", 0)]
    [InlineData("username=new&password=x&email=a@b&ldapAuthenticated=true", 0)]
    [InlineData("username=new&password=x&email=a@b&maxBitRate=100", 0)]
    [InlineData("username=new&password=x&email=a@b&musicFolderId=9", 70)]
    [InlineData("username=new&password=x&email=a@b&musicFolderId=1&musicFolderId=x", 70)]
    public async Task AUserIsNotAddedFromABadRequest(string arguments, int error)
    {
        var users = new SampleAccounts();
        await using var surface = await StartAsync(users: users);

        Assert.Equal(error, ErrorOf(await surface.GetJsonAsync("createUser", $"{AsAdmin}&{arguments}")));
        Assert.Equal(3, users.All.Count);
    }

    [Fact]
    public async Task AnUpdateChangesOnlyWhatItNames()
    {
        var users = new SampleAccounts().With(
            Other, account => account with { Email = "ann@b", MaximumBitRateKbps = 128, MusicRootIds = [1] });
        await using var surface = await StartAsync(users: users);

        Assert.True(IsOk(await surface.GetJsonAsync("updateUser", $"{AsAdmin}&username={Other}&downloadRole=false")));

        var changed = users.All[1];
        Assert.Equal(SampleAccounts.Everyday & ~AccountRoles.Download, changed.Roles);
        Assert.Equal(("ann@b", 128), (changed.Email, changed.MaximumBitRateKbps));
        Assert.Equal([1], changed.MusicRootIds!);
        Assert.Empty(users.Passwords);
    }

    [Fact]
    public async Task TwoUpdatesAtOnceOfOtherFieldsBothStand()
    {
        var users = new SampleAccounts();
        await using var surface = await StartAsync(users: users);

        var responses = await Task.WhenAll(
            surface.GetJsonAsync("updateUser", $"{AsAdmin}&username={Other}&downloadRole=false"),
            surface.GetJsonAsync("updateUser", $"{AsAdmin}&username={Other}&uploadRole=false"));

        Assert.All(responses, response => Assert.True(IsOk(response)));
        Assert.Equal(SampleAccounts.Everyday & ~AccountRoles.Download & ~AccountRoles.Upload, users.All[1].Roles);
    }

    [Fact]
    public async Task TheFoldersNamedAreTheOnesKept()
    {
        var users = new SampleAccounts().With(Other, account => account with { MusicRootIds = [1] });
        await using var surface = await StartAsync(users: users);

        await surface.GetJsonAsync(
            "updateUser", $"{AsAdmin}&username={Other}&musicFolderId=2&musicFolderId=1&maxBitRate=0&password=new");

        Assert.Equal([1, 2], users.All[1].MusicRootIds!);
        Assert.Equal("new", users.Passwords[Other]);
    }

    [Theory]
    [InlineData("updateUser", AccountChange.LastAdmin, 0)]
    [InlineData("deleteUser", AccountChange.LastAdmin, 0)]
    [InlineData("createUser", AccountChange.NameTaken, 0)]
    [InlineData("deleteUser", AccountChange.NotFound, 70)]
    public async Task WhatTheAccountsRefuseIsToldAndNoPasswordSet(string method, AccountChange refusal, int error)
    {
        var users = new SampleAccounts { Refusal = refusal };
        await using var surface = await StartAsync(users: users);

        var response = await surface.GetJsonAsync(method, $"{AsAdmin}&username={Other}&password=x&email=a@b");

        Assert.Equal(error, ErrorOf(response));
        Assert.Empty(users.Passwords);
    }

    [Fact]
    public async Task OnesOwnPasswordTakesTheSettingsRole()
    {
        var users = new SampleAccounts();
        await using var surface = await StartAsync(users: users);

        Assert.True(IsOk(await surface.GetJsonAsync("changePassword", $"{SignedIn}&username={Username}&password=new")));
        var again = $"u={Username}&p=new&{Common}";
        Assert.True(IsOk(await surface.GetJsonAsync("ping", again)));

        users.With(Username, account => account with { Roles = account.Roles & ~AccountRoles.Settings });
        Assert.Equal(50, ErrorOf(await surface.GetJsonAsync("changePassword", $"{again}&username={Username}&password=y")));
        Assert.Equal("new", users.Passwords[Username]);
    }

    [Fact]
    public async Task AnAdminChangesAnyPassword()
    {
        var users = new SampleAccounts();
        await using var surface = await StartAsync(users: users);

        Assert.True(IsOk(await surface.GetJsonAsync("changePassword", $"{AsAdmin}&username={Other}&password=new")));
        Assert.Equal(70, ErrorOf(await surface.GetJsonAsync("changePassword", $"{AsAdmin}&username=nobody&password=n")));
        Assert.Equal("new", Assert.Single(users.Passwords).Value);
    }

    [Fact]
    public async Task AnAdminsOwnPasswordTakesTheSettingsRoleToo()
    {
        var users = new SampleAccounts().With(
            Admin, account => account with { Roles = account.Roles & ~AccountRoles.Settings });
        await using var surface = await StartAsync(users: users);

        Assert.Equal(50, ErrorOf(await surface.GetJsonAsync("changePassword", $"{AsAdmin}&username={Admin}&password=n")));
        Assert.True(IsOk(await surface.GetJsonAsync("changePassword", $"{AsAdmin}&username={Other}&password=n")));
        Assert.Equal(Other, Assert.Single(users.Passwords).Key);
    }

    [Theory]
    [InlineData("stream", "id=so-1", AccountRoles.Stream)]
    [InlineData("hls.m3u8", "id=so-1", AccountRoles.Stream)]
    [InlineData("download", "id=so-1", AccountRoles.Download)]
    [InlineData("setRating", "id=so-1&rating=3", AccountRoles.Comment)]
    [InlineData("setRating", "id=so-1&rating=0", AccountRoles.Comment)]
    public async Task AMethodRefusesWithoutItsRole(string method, string arguments, AccountRoles role)
    {
        var listening = new SampleListening();
        var users = new SampleAccounts().With(Username, account => account with { Roles = account.Roles & ~role });
        await using var surface = await StartAsync(listening: listening, users: users);

        Assert.Equal(50, ErrorOf(await surface.GetJsonAsync(method, $"{SignedIn}&{arguments}")));
        Assert.Empty(listening.Writes);
    }

    [Theory]
    [InlineData("getMusicDirectory", "id=fo-1")]
    [InlineData("getArtist", "id=ar-1")]
    [InlineData("getAlbum", "id=al-1")]
    [InlineData("getSong", "id=so-1")]
    [InlineData("scrobble", "id=so-1")]
    [InlineData("star", "id=so-1")]
    [InlineData("star", "albumId=al-1")]
    [InlineData("star", "artistId=ar-1")]
    [InlineData("setRating", "id=so-1&rating=3")]
    [InlineData("createPlaylist", "name=n&songId=so-1")]
    [InlineData("stream", "id=so-1")]
    [InlineData("download", "id=so-1")]
    [InlineData("hls.m3u8", "id=so-1")]
    [InlineData("getCoverArt", "id=al-1")]
    [InlineData("getIndexes", "musicFolderId=1")]
    [InlineData("getAlbumList2", "type=newest&musicFolderId=1")]
    public async Task MusicOutsideAnAccountsFoldersIsNotFound(string method, string arguments)
    {
        await using var surface = await StartInSecondFolderAsync();

        Assert.Equal(70, ErrorOf(await surface.GetJsonAsync(method, $"{SignedIn}&{arguments}")));
    }

    [Theory]
    [InlineData("getMusicFolders", "")]
    [InlineData("getIndexes", "")]
    [InlineData("getArtists", "")]
    [InlineData("getGenres", "")]
    [InlineData("getAlbumList", "type=newest")]
    [InlineData("getAlbumList2", "type=starred")]
    [InlineData("getRandomSongs", "")]
    [InlineData("getSongsByGenre", "genre=Rock")]
    [InlineData("getStarred", "")]
    [InlineData("getStarred2", "")]
    [InlineData("search2", "query=")]
    [InlineData("search3", "query=")]
    [InlineData("getLyrics", "title=Taxman")]
    public async Task ListsShowNothingFromOutsideAnAccountsFolders(string method, string arguments)
    {
        await using var surface = await StartInSecondFolderAsync();

        var body = await surface.GetAsync($"/rest/{method}?{SignedIn}&{arguments}&f=json");

        Assert.Contains("\"status\":\"ok\"", body, StringComparison.Ordinal);
        Assert.DoesNotContain("Taxman", body, StringComparison.Ordinal);
        Assert.DoesNotContain("Beatles", body, StringComparison.Ordinal);
        Assert.DoesNotContain("Revolver", body, StringComparison.Ordinal);
        Assert.DoesNotContain("Rock", body, StringComparison.Ordinal);
        Assert.DoesNotContain("\"name\":\"Music\"", body, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("format=raw")]
    [InlineData("")]
    [InlineData("maxBitRate=320&format=mp3")]
    public async Task AStreamIsHeldToTheAccountsLimit(string arguments)
    {
        var users = new SampleAccounts().With(Username, account => account with { MaximumBitRateKbps = 64 });
        await using var surface = await StartAsync(users: users);

        using var response = await surface.Client.GetAsync($"/rest/stream?{SignedIn}&id=so-1&{arguments}", Stop);

        Assert.NotEqual("audio/wav", response.Content.Headers.ContentType!.MediaType);
        var bytes = await response.Content.ReadAsByteArrayAsync(Stop);
        Assert.InRange(bytes.Length * 8 / SampleMedia.Seconds / 1000, 20, 80);
    }

    [Fact]
    public async Task HlsLinksCarryTheAccountsLimitAndStopWithIt()
    {
        var users = new SampleAccounts().With(Username, account => account with { MaximumBitRateKbps = 64 });
        await using var surface = await StartAsync(users: users);

        var playlist = await surface.GetAsync($"/rest/hls.m3u8?{SignedIn}&id=so-1&bitRate=320&bitRate=256");
        var segment = playlist.Split('\n').First(line => line.StartsWith("hlsSegment", StringComparison.Ordinal));
        Assert.DoesNotContain("STREAM-INF", playlist, StringComparison.Ordinal);
        Assert.Contains("bitRate=64&", segment, StringComparison.Ordinal);

        async Task<string?> FollowAsync()
        {
            using var response = await surface.Client.GetAsync($"/rest/{segment}", Stop);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return response.Content.Headers.ContentType!.MediaType;
        }

        Assert.Equal("video/mp2t", await FollowAsync());
        var allowed = users.All[0];
        users.With(Username, account => account with { Roles = account.Roles & ~AccountRoles.Stream });
        Assert.Equal("text/xml", await FollowAsync());
        users.With(Username, _ => allowed);
        users.All.RemoveAt(0);
        Assert.Equal("text/xml", await FollowAsync());
        users.All.Add(allowed with { Id = "another" });
        Assert.Equal("text/xml", await FollowAsync());
    }

    [Fact]
    public async Task HlsLinksAreHeldToTheLimitAndFoldersOfWhenTheyAreFollowed()
    {
        var users = new SampleAccounts();
        await using var surface = await StartAsync(media: new SampleMedia { LivesInFirstRoot = true }, users: users);
        var variants = await surface.GetAsync($"/rest/hls.m3u8?{SignedIn}&id=so-1&bitRate=320&bitRate=256");
        var variant = FirstLink(variants, "hlsVariant");
        var segment = FirstLink(await surface.GetAsync($"/rest/{variant}"), "hlsSegment");

        users.With(Username, account => account with { MaximumBitRateKbps = 32 });

        Assert.Contains("bitRate=32&", await surface.GetAsync($"/rest/{variant}"), StringComparison.Ordinal);
        var bytes = await surface.Client.GetByteArrayAsync($"/rest/{segment}", Stop);
        Assert.InRange(bytes.Length, 1, 100_000);

        users.With(Username, account => account with { MusicRootIds = [2] });
        foreach (var link in new[] { variant, segment })
        {
            Assert.Contains("code=\"70\"", await surface.GetAsync($"/rest/{link}"), StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task NowPlayingShowsOnlyWhatItsReaderMaySee()
    {
        var listening = new SampleListening
        {
            Playing = [new PlayingNow(Other, "so-1", SampleListening.Now, 1, "player")],
        };
        await using var surface = await StartAsync(
            library: new SampleLibrary { LivesInFirstRoot = true },
            listening: listening,
            users: new SampleAccounts().With(Username, account => account with { MusicRootIds = [2] }));

        var body = await surface.GetAsync($"/rest/getNowPlaying?{SignedIn}&f=json");

        Assert.Contains("\"nowPlaying\"", body, StringComparison.Ordinal);
        Assert.DoesNotContain("Taxman", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AMarkOnMusicNoLongerSeenCanStillBeRemoved()
    {
        var listening = new SampleListening();
        await using var surface = await StartAsync(
            library: new SampleLibrary { LivesInFirstRoot = true },
            listening: listening,
            users: new SampleAccounts().With(Username, account => account with { MusicRootIds = [2] }));

        Assert.True(IsOk(await surface.GetJsonAsync("unstar", $"{SignedIn}&id=fo-2")));

        Assert.Contains("al-1", Assert.Single(listening.Writes).Ids, StringComparison.Ordinal);
    }

    private static string FirstLink(string playlist, string method) =>
        playlist.Split('\n').First(line => line.StartsWith(method, StringComparison.Ordinal));

    [Fact]
    public async Task APlaylistShowsOnlyWhatItsReaderMaySee()
    {
        var users = new SampleAccounts().With(Username, account => account with { MusicRootIds = [2] });
        var playlists = new SamplePlaylists();
        await playlists.AddAsync(Username, "mine", ["so-1"], Stop);
        await using var surface = await StartAsync(
            library: new SampleLibrary { LivesInFirstRoot = true }, playlists: playlists, users: users);

        var playlist = (await surface.GetJsonAsync("getPlaylist", $"{SignedIn}&id=pl-1")).GetProperty("playlist");

        Assert.Equal(0, playlist.GetProperty("songCount").GetInt32());
    }

    private static Task<SurfaceUnderTest> StartInSecondFolderAsync() => StartAsync(
        library: new SampleLibrary { LivesInFirstRoot = true },
        listening: new SampleListening { Hearted = ["so-1", "al-1", "ar-1", "fo-1"] },
        media: new SampleMedia { LivesInFirstRoot = true },
        users: new SampleAccounts().With(Username, account => account with { MusicRootIds = [2] }));
}
