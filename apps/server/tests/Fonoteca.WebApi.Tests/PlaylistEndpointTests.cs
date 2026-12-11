using System.Net;
using System.Text.Json;
using Fonoteca.Library.Playlists;
using Fonoteca.Listening.Accounts;
using static Fonoteca.WebApi.Tests.FakePlaylists;

namespace Fonoteca.WebApi.Tests;

public sealed class PlaylistEndpointTests(Postgres postgres)
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private async Task<(WebApiUnderTest Api, Browser Ann, FakePlaylists Playlists)> StartAsync()
    {
        var api = await WebApiUnderTest.StartAsync(postgres);
        await api.AddAsync("ann", AccountRoles.None);
        var ann = api.OpenBrowser();
        await ann.SignInAsync("ann");
        var playlists = api.Get<FakePlaylists>();
        playlists.Held["pl-Mine"] = Record("pl-Mine", "Mine", null, true, null, Line(Alpha), MissingLine("Vocalise"), Line(Beta));
        playlists.Held["pl-Bos"] = Record("pl-Bos", "Bos", "bo", false, null, Line(Alpha));
        playlists.Held["pl-Shared"] = Record("pl-Shared", "Shared", "bo", true, null, Line(Beta));
        return (api, ann, playlists);
    }

    private static string[] Ids(JsonElement lines) => [.. lines.EnumerateArray().Select(line => line.GetProperty("key").GetString()!)];

    [Theory]
    [InlineData("GET", "/api/playlists")]
    [InlineData("GET", "/api/playlists/pl-Mine")]
    [InlineData("DELETE", "/api/playlists/pl-Mine")]
    [InlineData("POST", "/api/playlists/smart/preview")]
    public async Task AVisitorWithNoSessionIsRefused(string method, string path)
    {
        await using var api = await WebApiUnderTest.StartAsync(postgres);

        var response = await api.OpenBrowser().SendAsync(new HttpMethod(method), path, null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task TheListHoldsWhatTheAccountMaySeeWithItsFiguresAndCovers()
    {
        var (api, ann, playlists) = await StartAsync();
        await using var _ = api;

        var list = await Browser.ReadAsync(await ann.GetAsync("/api/playlists"));

        Assert.Equal(2, list.GetProperty("count").GetInt32());
        var mine = list.GetProperty("playlists")[0];
        Assert.Equal(["Mine", "Shared"], list.GetProperty("playlists").EnumerateArray().Select(item => item.GetProperty("name").GetString()));
        Assert.Equal(("Playlists/Mine.m3u8", 2, 1, 200, false), (mine.GetProperty("path").GetString(), mine.GetProperty("songCount").GetInt32(), mine.GetProperty("missingCount").GetInt32(), mine.GetProperty("durationSeconds").GetInt32(), mine.GetProperty("isSmart").GetBoolean()));
        Assert.Equal(["al-1", "al-2"], mine.GetProperty("coverIds").EnumerateArray().Select(cover => cover.GetString()));
        Assert.NotNull(playlists.LastScope);
    }

    [Fact]
    public async Task APlaylistIsReadWithItsMissingLinesKeepingTheirText()
    {
        var (api, ann, _) = await StartAsync();
        await using var _ = api;

        var view = await Browser.ReadAsync(await ann.GetAsync("/api/playlists/pl-Mine"));

        var lines = view.GetProperty("lines");
        Assert.Equal(["so-1", "missing:Vocalise", "so-2"], Ids(lines));
        var missing = lines[1];
        Assert.Equal((false, "Vocalise", "Jackie", 200, 1), (missing.GetProperty("isHeld").GetBoolean(), missing.GetProperty("title").GetString(), missing.GetProperty("artist").GetString(), missing.GetProperty("seconds").GetInt32(), missing.GetProperty("position").GetInt32()));
        Assert.Equal(("al-1", "FLAC 16/44.1"), (lines[0].GetProperty("coverId").GetString(), lines[0].GetProperty("format").GetString()));
        Assert.Equal(HttpStatusCode.NotFound, (await ann.GetAsync("/api/playlists/pl-Bos")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ann.GetAsync("/api/playlists/pl-nothing")).StatusCode);
    }

    [Fact]
    public async Task ANewPlaylistNeedsAUsableNameAndIsEmpty()
    {
        var (api, ann, playlists) = await StartAsync();
        await using var _ = api;

        Assert.Equal(HttpStatusCode.BadRequest, (await ann.PostAsync("/api/playlists", new { name = "  " })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await ann.PostAsync("/api/playlists", new { name = new string('x', 201) })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await ann.PostAsync("/api/playlists", new { name = "a\nb" })).StatusCode);

        var created = await Browser.ReadAsync(await ann.PostAsync("/api/playlists", new { name = " Soprano " }));

        Assert.Equal("Soprano", created.GetProperty("playlist").GetProperty("name").GetString());
        Assert.Empty(created.GetProperty("lines").EnumerateArray());
        Assert.Null(playlists.Held["pl-Soprano"].Summary.Owner);
    }

    [Fact]
    public async Task SongsAreAddedRemovedAndReorderedAndWhatCannotBeDoneIsRefused()
    {
        var (api, ann, _) = await StartAsync();
        await using var _ = api;

        var added = await Browser.ReadAsync(await ann.PostAsync("/api/playlists/pl-Mine/songs", new { songIds = new[] { "so-2" } }));
        Assert.Equal(["so-1", "missing:Vocalise", "so-2", "so-2"], Ids(added.GetProperty("lines")));
        Assert.Equal(HttpStatusCode.NotFound, (await ann.PostAsync("/api/playlists/pl-Mine/songs", new { songIds = new[] { "so-9" } })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await ann.PostAsync("/api/playlists/pl-Mine/songs", new { songIds = Array.Empty<string>() })).StatusCode);

        var removed = await Browser.ReadAsync(await ann.DeleteAsync("/api/playlists/pl-Mine/lines/1"));
        Assert.Equal(["so-1", "so-2", "so-2"], Ids(removed.GetProperty("lines")));
        Assert.Equal(HttpStatusCode.NotFound, (await ann.DeleteAsync("/api/playlists/pl-Mine/lines/3")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ann.DeleteAsync("/api/playlists/pl-Mine/lines/-1")).StatusCode);

        var reordered = await Browser.ReadAsync(await ann.PutAsync("/api/playlists/pl-Mine/order", new { order = new[] { 2, 0, 1 } }));
        Assert.Equal(["so-2", "so-1", "so-2"], Ids(reordered.GetProperty("lines")));
        foreach (var bad in new[] { new[] { 0, 1 }, [0, 0, 1], [0, 1, 3] })
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await ann.PutAsync("/api/playlists/pl-Mine/order", new { order = bad })).StatusCode);
        }
    }

    [Fact]
    public async Task ARenameAndACommentAreAnEditAndSomebodyElsesPrivatePlaylistIsNotAnAccountsToChange()
    {
        var (api, ann, playlists) = await StartAsync();
        await using var _ = api;
        playlists.Held["pl-Theirs"] = Record("pl-Theirs", "Theirs", "bo", true, null, Line(Alpha));

        var edited = await Browser.ReadAsync(await ann.SendAsync(HttpMethod.Patch, "/api/playlists/pl-Mine", new { name = "Better" }, null));
        Assert.Equal("Better", edited.GetProperty("playlist").GetProperty("name").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, (await ann.SendAsync(HttpMethod.Patch, "/api/playlists/pl-Mine", new { name = "" }, null)).StatusCode);

        Assert.Equal(HttpStatusCode.Forbidden, (await ann.SendAsync(HttpMethod.Patch, "/api/playlists/pl-Theirs", new { name = "Mine now" }, null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ann.PostAsync("/api/playlists/pl-Theirs/songs", new { songIds = new[] { "so-1" } })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ann.DeleteAsync("/api/playlists/pl-Theirs")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ann.DeleteAsync("/api/playlists/pl-Bos")).StatusCode);
        Assert.Contains("pl-Theirs", playlists.Held.Keys);

        Assert.Equal(HttpStatusCode.NoContent, (await ann.DeleteAsync("/api/playlists/pl-Mine")).StatusCode);
    }

    [Theory]
    [InlineData(PlaylistRefusal.WritesOff)]
    [InlineData(PlaylistRefusal.NotMounted)]
    [InlineData(PlaylistRefusal.NotWritable)]
    [InlineData(PlaylistRefusal.NoTrash)]
    public async Task AChangeTheLibraryRefusesIsAConflict(PlaylistRefusal refusal)
    {
        var (api, ann, playlists) = await StartAsync();
        await using var _ = api;
        playlists.Refuse = refusal;

        Assert.Equal(HttpStatusCode.Conflict, (await ann.PostAsync("/api/playlists", new { name = "New" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await ann.PostAsync("/api/playlists/pl-Mine/songs", new { songIds = new[] { "so-1" } })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await ann.DeleteAsync("/api/playlists/pl-Mine")).StatusCode);
        Assert.Contains("pl-Mine", playlists.Held.Keys);
    }

    private static SmartRules SomeRules => new(new SmartGroup(SmartMatch.All, [new("genre", "isAnyOf", ["Jazz"])], []), SmartOrders.Random, 50, 3);

    [Fact]
    public async Task SmartRulesArePreviewedUnsavedAndSavedAndWithWritesOffSavingIsADryRun()
    {
        var (api, ann, playlists) = await StartAsync();
        await using var _ = api;

        var preview = await Browser.ReadAsync(await ann.PostAsync("/api/playlists/smart/preview", new { rules = SomeRules }));
        Assert.Equal((2, 200), (preview.GetProperty("songCount").GetInt32(), preview.GetProperty("durationSeconds").GetInt32()));
        Assert.Equal(["so-1", "so-2"], Ids(preview.GetProperty("songs")));
        Assert.DoesNotContain("pl-Jazz", playlists.Held.Keys);

        var created = await Browser.ReadAsync(await ann.PostAsync("/api/playlists/smart", new { name = "Jazz", rules = SomeRules }));
        Assert.True(created.GetProperty("written").GetBoolean());
        Assert.True(created.GetProperty("playlist").GetProperty("playlist").GetProperty("isSmart").GetBoolean());
        Assert.Equal("random", created.GetProperty("playlist").GetProperty("rules").GetProperty("order").GetString());

        playlists.WritesAllowed = false;
        var dry = await Browser.ReadAsync(await ann.PutAsync("/api/playlists/pl-Jazz/rules", new { rules = SomeRules }));
        Assert.False(dry.GetProperty("written").GetBoolean());
        var dryNew = await Browser.ReadAsync(await ann.PostAsync("/api/playlists/smart", new { name = "Other", rules = SomeRules }));
        Assert.False(dryNew.GetProperty("written").GetBoolean());
        Assert.Equal(JsonValueKind.Null, dryNew.GetProperty("playlist").ValueKind);
    }

    [Fact]
    public async Task RulesTheLibraryCannotRunAreRefusedAndAStaticPlaylistHasNoRules()
    {
        var (api, ann, _) = await StartAsync();
        await using var _ = api;
        var bad = SomeRules with { Order = "loudest" };

        Assert.Equal(HttpStatusCode.BadRequest, (await ann.PostAsync("/api/playlists/smart/preview", new { rules = bad })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await ann.PostAsync("/api/playlists/smart/preview", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await ann.PostAsync("/api/playlists/smart", new { name = "", rules = SomeRules })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await ann.PostAsync("/api/playlists/smart", new { name = "x", rules = bad })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ann.PutAsync("/api/playlists/pl-Mine/rules", new { rules = SomeRules })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ann.PutAsync("/api/playlists/pl-nothing/rules", new { rules = SomeRules })).StatusCode);
    }

    [Fact]
    public async Task TheFieldCatalogueNamesEveryFieldWithItsOperators()
    {
        var (api, ann, _) = await StartAsync();
        await using var _ = api;

        var fields = await Browser.ReadAsync(await ann.GetAsync("/api/playlists/smart/fields"));

        Assert.Equal(SmartFields.All.Count, fields.GetArrayLength());
        var year = fields.EnumerateArray().Single(field => field.GetProperty("id").GetString() == "year");
        Assert.Equal(["is", "isNot", "atLeast", "atMost"], year.GetProperty("operators").EnumerateArray().Select(each => each.GetString()));
        Assert.Equal("Number", year.GetProperty("kind").GetString());
    }

    [Fact]
    public async Task ImproveCountsEachKindAppliesTheTwoItCanAndLeavesABetterCopyToADownload()
    {
        var (api, ann, playlists) = await StartAsync();
        await using var _ = api;

        var found = await Browser.ReadAsync(await ann.GetAsync("/api/playlists/pl-Mine/improvements"));

        Assert.Equal(3, found.GetProperty("total").GetInt32());
        Assert.Equal("Ann, Alpha: listed as MP3; now FLAC 16/44.1 in the library.", found.GetProperty("missingFiles").GetProperty("items")[0].GetProperty("sentence").GetString());
        var better = found.GetProperty("betterQuality").GetProperty("items")[0];
        Assert.Equal(("qobuz", "q-1", "al-1"), (better.GetProperty("providerId").GetString(), better.GetProperty("offeredAlbumId").GetString(), better.GetProperty("heldAlbumId").GetString()));
        Assert.Equal("Ann, Album al-1: FLAC 16/44.1 here, FLAC 24/96 on qobuz.", better.GetProperty("sentence").GetString());
        Assert.NotNull(playlists.ImprovementsAskedBy);

        Assert.Equal(1, (await Browser.ReadAsync(await ann.PostAsync("/api/playlists/pl-Mine/improvements/missing-files"))).GetProperty("count").GetInt32());
        Assert.Equal(2, (await Browser.ReadAsync(await ann.PostAsync("/api/playlists/pl-Mine/improvements/duplicates"))).GetProperty("count").GetInt32());
        Assert.Equal(HttpStatusCode.BadRequest, (await ann.PostAsync("/api/playlists/pl-Mine/improvements/better-quality")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ann.GetAsync("/api/playlists/pl-Bos/improvements")).StatusCode);

        playlists.Held["pl-Smart"] = Record("pl-Smart", "Smart", null, true, SomeRules, Line(Alpha));
        Assert.Equal(HttpStatusCode.Conflict, (await ann.GetAsync("/api/playlists/pl-Smart/improvements")).StatusCode);
    }

    [Fact]
    public async Task TheOpenApiDocumentNamesThePlaylistRoutes()
    {
        await using var api = await WebApiUnderTest.StartAsync(postgres);

        var paths = (await Browser.ReadAsync(await api.OpenBrowser().GetAsync("/openapi/v1.json"))).GetProperty("paths");

        foreach (var path in new[] { "/api/playlists", "/api/playlists/{id}", "/api/playlists/{id}/songs", "/api/playlists/{id}/lines/{position}", "/api/playlists/{id}/order", "/api/playlists/{id}/rules", "/api/playlists/smart", "/api/playlists/smart/preview", "/api/playlists/smart/fields", "/api/playlists/{id}/improvements", "/api/playlists/{id}/improvements/{kind}" })
        {
            Assert.True(paths.TryGetProperty(path, out _), path);
        }
    }
}
