using System.Net;
using Fonoteca.Listening.Accounts;

namespace Fonoteca.WebApi.Tests;

public sealed class FollowingEndpointTests(Postgres postgres)
{
    [Fact]
    public async Task AnyAccountFollowsItsOwnArtistsAndNobodyElsesAreShown()
    {
        await using var api = await WebApiUnderTest.StartAsync(postgres);
        await api.AddAsync("ann", AccountRoles.Stream);
        await api.AddAsync("bob", AccountRoles.Stream);
        var ann = api.OpenBrowser();
        await ann.SignInAsync("ann");
        var bob = api.OpenBrowser();
        await bob.SignInAsync("bob");

        Assert.Equal(HttpStatusCode.NoContent, (await ann.PostAsync("/api/follows", new { name = "Björk" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await ann.PostAsync("/api/follows", new { name = "Björk" })).StatusCode);

        Assert.Equal(["Björk"], (await Browser.ReadAsync(await ann.GetAsync("/api/follows"))).EnumerateArray().Select(follow => follow.GetProperty("name").GetString()));
        Assert.Equal(0, (await Browser.ReadAsync(await bob.GetAsync("/api/follows"))).GetArrayLength());
        Assert.Equal(HttpStatusCode.NotFound, (await bob.DeleteAsync("/api/follows?name=Bj%C3%B6rk")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await ann.DeleteAsync("/api/follows?name=Bj%C3%B6rk")).StatusCode);
    }

    [Fact]
    public async Task ABlankNameIsRefused()
    {
        await using var api = await WebApiUnderTest.StartAsync(postgres);
        await api.AddAsync("ann", AccountRoles.Stream);
        var ann = api.OpenBrowser();
        await ann.SignInAsync("ann");

        Assert.Equal(HttpStatusCode.BadRequest, (await ann.PostAsync("/api/follows", new { name = "" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await ann.PostAsync("/api/follows", new { })).StatusCode);
    }

    [Fact]
    public async Task WantedIsReadRefreshedAndDismissedAsTheSignedInAccount()
    {
        await using var api = await WebApiUnderTest.StartAsync(postgres);
        await api.AddAsync("ann", AccountRoles.Stream);
        var ann = api.OpenBrowser();
        await ann.SignInAsync("ann");
        var following = api.Get<FakeFollowing>();

        var wanted = await Browser.ReadAsync(await ann.GetAsync("/api/wanted"));
        Assert.Equal("Title", wanted.GetProperty("albums")[0].GetProperty("title").GetString());
        Assert.Equal(HttpStatusCode.NoContent, (await ann.PostAsync("/api/wanted/refresh", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await ann.PostAsync("/api/wanted/dismissals", new { artist = "Artist", title = "Title" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await ann.PostAsync("/api/wanted/dismissals", new { title = "Title" })).StatusCode);
        Assert.Single(following.Refreshed);
        Assert.Single(following.Dismissals);

        Assert.Equal(HttpStatusCode.NoContent, (await ann.DeleteAsync("/api/wanted/dismissals?artist=Artist&title=Title")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ann.DeleteAsync("/api/wanted/dismissals?artist=Artist&title=Title")).StatusCode);
    }

    [Fact]
    public async Task AWantIsAddedTakenBackAndItsOfferOpenedAsTheSignedInAccount()
    {
        await using var api = await WebApiUnderTest.StartAsync(postgres);
        await api.AddAsync("ann", AccountRoles.Stream);
        var ann = api.OpenBrowser();
        await ann.SignInAsync("ann");
        var following = api.Get<FakeFollowing>();

        Assert.Equal(HttpStatusCode.NoContent, (await ann.PostAsync("/api/wanted/wants", new { artist = "Artist", title = "Title", year = 1999 })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await ann.PostAsync("/api/wanted/wants", new { artist = "", title = "Title" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await ann.PostAsync("/api/wanted/wants", new { artist = "Artist", title = "twice" })).StatusCode);
        Assert.Equal(1999, following.Wants.Single(want => want.Want is { Artist: "Artist", Title: "Title" }).Want.Year);

        Assert.Equal(HttpStatusCode.NoContent, (await ann.DeleteAsync("/api/wanted/wants?artist=Artist&title=Title")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ann.DeleteAsync("/api/wanted/wants?artist=Artist&title=Title")).StatusCode);

        var offer = await Browser.ReadAsync(await ann.GetAsync("/api/wanted/offers/qobuz/al-1?heldAlbumId=held"));
        Assert.True(offer.GetProperty("tracks")[0].GetProperty("held").GetBoolean());
        Assert.Equal(HttpStatusCode.NotFound, (await ann.GetAsync("/api/wanted/offers/qobuz/nope")).StatusCode);
        Assert.Equal(HttpStatusCode.BadGateway, (await ann.GetAsync("/api/wanted/offers/qobuz/broken")).StatusCode);
    }

    [Fact]
    public async Task NobodyUnsignedMayAsk()
    {
        await using var api = await WebApiUnderTest.StartAsync(postgres);
        var stranger = api.OpenBrowser();

        Assert.Equal(HttpStatusCode.Unauthorized, (await stranger.GetAsync("/api/follows")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await stranger.GetAsync("/api/wanted")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await stranger.PostAsync("/api/wanted/wants", new { artist = "A", title = "T" })).StatusCode);
    }
}
