using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace Fonoteca.Mcp.Tests;

public sealed class FollowingToolTests
{
    [Fact]
    public async Task NoTokenSetIsNotFoundAndAWrongOneIsUnauthorized()
    {
        await using (var off = await McpUnderTest.StartAsync(token: null))
        {
            Assert.Equal(HttpStatusCode.NotFound, (await off.Client.PostAsJsonAsync("/mcp", new { jsonrpc = "2.0", id = 1, method = "tools/list" }, TestContext.Current.CancellationToken)).StatusCode);
        }

        await using var api = await McpUnderTest.StartAsync();
        api.Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "wrong");
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.Client.PostAsJsonAsync("/mcp", new { jsonrpc = "2.0", id = 1, method = "tools/list" }, TestContext.Current.CancellationToken)).StatusCode);
    }

    [Fact]
    public async Task EveryToolIsListedWithItsRequiredArguments()
    {
        await using var api = await McpUnderTest.StartAsync();

        var tools = (await api.RpcAsync("tools/list")).GetProperty("result").GetProperty("tools").EnumerateArray().ToList();

        Assert.Equal(11, tools.Count);
        var want = tools.Single(tool => tool.GetProperty("name").GetString() == "want_album");
        Assert.Equal(["artist", "title"], want.GetProperty("inputSchema").GetProperty("required").EnumerateArray().Select(name => name.GetString()));
    }

    [Fact]
    public async Task FollowsAreMadeAndReadAsTheAgentAccount()
    {
        await using var api = await McpUnderTest.StartAsync();

        Assert.Equal("\"Added\"", await api.CallAsync("follow_artist", new { name = "Björk" }));
        Assert.Equal([(FollowingTools.AgentAccountId, "Björk")], api.Following.Followed);
        Assert.Contains("Björk", await api.CallAsync("list_follows"));
        Assert.Equal("true", await api.CallAsync("unfollow_artist", new { name = "Björk" }));
        Assert.Equal("false", await api.CallAsync("unfollow_artist", new { name = "Björk" }));
    }

    [Fact]
    public async Task WantsAreAskedForAndTakenBackAsTheAgentAccount()
    {
        await using var api = await McpUnderTest.StartAsync();

        Assert.Equal("\"Added\"", await api.CallAsync("want_album", new { artist = "Artist", title = "Title", year = 1999, releaseGroupId = "rg" }));
        var (account, want) = api.Following.Wants.Single();
        Assert.Equal(FollowingTools.AgentAccountId, account);
        Assert.Equal(("Artist", "Title", 1999, "rg"), (want.Artist, want.Title, want.Year, want.ReleaseGroupId));

        Assert.Equal("true", await api.CallAsync("unwant_album", new { artist = "Artist", title = "Title" }));
        Assert.Equal("false", await api.CallAsync("unwant_album", new { artist = "Artist", title = "Title" }));
        Assert.Equal("true", await api.CallAsync("dismiss_album", new { artist = "Artist", title = "Title" }));
        Assert.Equal("Refreshed", JsonSerializer.Deserialize<string>(await api.CallAsync("refresh_wanted")));
        Assert.Equal([FollowingTools.AgentAccountId], api.Following.Refreshed);
    }

    [Fact]
    public async Task UpgradesAreOnlyTheWantedAlbumsThatAreUpgrades()
    {
        await using var api = await McpUnderTest.StartAsync();

        var upgrades = JsonDocument.Parse(await api.CallAsync("list_upgrades")).RootElement;
        var wanted = JsonDocument.Parse(await api.CallAsync("list_wanted")).RootElement.GetProperty("albums");

        Assert.Equal(2, wanted.GetArrayLength());
        Assert.Equal("Held", upgrades.EnumerateArray().Single().GetProperty("title").GetString());
    }

    [Fact]
    public async Task AMissingRequiredArgumentOrAnUnknownToolIsAnErrorBeforeTheModuleIsCalled()
    {
        await using var api = await McpUnderTest.StartAsync();

        Assert.Equal("error: Needed: title", await api.CallAsync("want_album", new { artist = "Artist" }));
        Assert.Equal("error: No such tool", await api.CallAsync("nope"));
        Assert.Empty(api.Following.Wants);
    }
}
