using System.Net;
using System.Net.Http.Headers;
using Fonoteca.Listening.Accounts;

namespace Fonoteca.WebApi.Tests;

public sealed class SharedEndpointTests(Postgres postgres)
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private async Task<(WebApiUnderTest Api, Browser Browser)> SignedInAsync(string name, AccountRoles roles, IReadOnlyList<int>? roots = null)
    {
        var api = await WebApiUnderTest.StartAsync(postgres);
        await api.AddAsync(name, roles, roots);
        var browser = api.OpenBrowser();
        await browser.SignInAsync(name);
        return (api, browser);
    }

    [Theory]
    [InlineData("/api/passes")]
    [InlineData("/api/needs-you")]
    [InlineData("/api/needs-you/count")]
    [InlineData("/api/system")]
    [InlineData("/api/media/songs/so-1/stream")]
    [InlineData("/api/media/covers/al-1")]
    public async Task AVisitorWithNoSessionIsRefused(string path)
    {
        await using var api = await WebApiUnderTest.StartAsync(postgres);

        Assert.Equal(HttpStatusCode.Unauthorized, (await api.OpenBrowser().GetAsync(path)).StatusCode);
    }

    [Fact]
    public async Task PassesAreTheSevenStepsWithTheOnesNobodyReportsNotAvailable()
    {
        var (api, ann) = await SignedInAsync("ann", AccountRoles.None);
        await using var _ = api;

        var flow = await Browser.ReadAsync(await ann.GetAsync("/api/passes"));

        var steps = flow.GetProperty("steps");
        Assert.Equal(7, steps.GetArrayLength());
        Assert.Equal("Scan", steps[0].GetProperty("pass").GetString());
        Assert.Equal("Running", steps[0].GetProperty("state").GetString());
        Assert.Equal(40, steps[0].GetProperty("progress").GetProperty("itemsDone").GetInt32());
        Assert.Equal("NotAvailable", steps[6].GetProperty("state").GetString());
        Assert.Equal("Write tags", steps[6].GetProperty("pass").GetString());
        Assert.Equal(1, flow.GetProperty("running").GetProperty("step").GetInt32());
    }

    [Fact]
    public async Task NeedsYouListsEveryKindAndItsTotal()
    {
        var (api, ann) = await SignedInAsync("ann", AccountRoles.None);
        await using var _ = api;

        var counts = await Browser.ReadAsync(await ann.GetAsync("/api/needs-you"));
        var total = await Browser.ReadAsync(await ann.GetAsync("/api/needs-you/count"));

        Assert.Equal(5, counts.GetProperty("kinds").GetArrayLength());
        Assert.Equal("Unidentified", counts.GetProperty("kinds")[0].GetProperty("kind").GetString());
        Assert.Equal(14, counts.GetProperty("kinds")[0].GetProperty("count").GetInt32());
        Assert.Equal(18, counts.GetProperty("total").GetInt32());
        Assert.Equal(18, total.GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task SystemShowsWhichProvidersLackASecretToAnAdministratorOnly()
    {
        var (api, admin) = await SignedInAsync("root", AccountRoles.Admin);
        await using var _ = api;
        await api.AddAsync("ann", AccountRoles.None);
        var ann = api.OpenBrowser();
        await ann.SignInAsync("ann");

        var forAdmin = await Browser.ReadAsync(await admin.GetAsync("/api/system"));
        var forAnn = await Browser.ReadAsync(await ann.GetAsync("/api/system"));

        Assert.True(forAdmin.GetProperty("fileWritesAllowed").GetBoolean());
        Assert.Equal("qobuz", forAdmin.GetProperty("providerSecrets")[0].GetProperty("providerId").GetString());
        Assert.False(forAdmin.GetProperty("providerSecrets")[0].GetProperty("isSet").GetBoolean());
        Assert.True(forAnn.GetProperty("fileWritesAllowed").GetBoolean());
        Assert.Equal(0, forAnn.GetProperty("providerSecrets").GetArrayLength());
    }

    [Fact]
    public async Task StreamingNeedsTheStreamRole()
    {
        var (api, ann) = await SignedInAsync("ann", AccountRoles.Settings);
        await using var _ = api;

        Assert.Equal(HttpStatusCode.Forbidden, (await ann.GetAsync("/api/media/songs/so-1/stream")).StatusCode);
    }

    [Fact]
    public async Task ASongIsSentWholeOrByRangeWithinTheAccountsFolders()
    {
        var (api, ann) = await SignedInAsync("ann", AccountRoles.Stream, [2]);
        await using var _ = api;

        var whole = await ann.GetAsync("/api/media/songs/so-1/stream");
        var part = await ann.SendAsync(HttpMethod.Get, "/api/media/songs/so-1/stream", null, request => request.Headers.Range = new RangeHeaderValue(2, 4));

        Assert.Equal(HttpStatusCode.OK, whole.StatusCode);
        Assert.Equal("audio/flac", whole.Content.Headers.ContentType!.MediaType);
        Assert.Equal(FakeMedia.Bytes, await whole.Content.ReadAsByteArrayAsync(Cancel));
        Assert.Equal(HttpStatusCode.PartialContent, part.StatusCode);
        Assert.Equal(new byte[] { 2, 3, 4 }, await part.Content.ReadAsByteArrayAsync(Cancel));
        Assert.Equal([2], api.Get<FakeMedia>().ScopeAsked!.RootIds);
        Assert.Null(api.Get<FakeTranscoder>().Asked);
    }

    [Fact]
    public async Task ASongThatIsNotHeldIsNotFound()
    {
        var (api, ann) = await SignedInAsync("ann", AccountRoles.Stream);
        await using var _ = api;

        Assert.Equal(HttpStatusCode.NotFound, (await ann.GetAsync("/api/media/songs/so-2/stream")).StatusCode);
    }

    [Fact]
    public async Task AnAccountWithABitRateLimitIsSentATranscodeBelowIt()
    {
        await using var api = await WebApiUnderTest.StartAsync(postgres);
        await api.Accounts.AddAsync(new Account("ann") { Roles = AccountRoles.Stream, MaximumBitRateKbps = 128 }, WebApiUnderTest.Password, Cancel);
        var ann = api.OpenBrowser();
        await ann.SignInAsync("ann");

        var response = await ann.GetAsync("/api/media/songs/so-1/stream");

        Assert.Equal(FakeTranscoder.Output, await response.Content.ReadAsByteArrayAsync(Cancel));
        Assert.Equal(128, api.Get<FakeTranscoder>().Asked!.Kbps);
    }

    [Fact]
    public async Task ACoverIsSentWithTheSizeAskedWithinTheAccountsFolders()
    {
        var (api, ann) = await SignedInAsync("ann", AccountRoles.None, [1]);
        await using var _ = api;

        var response = await ann.GetAsync("/api/media/covers/al-1?size=300");

        Assert.Equal("image/png", response.Content.Headers.ContentType!.MediaType);
        Assert.Equal(WebApiUnderTest.Png, await response.Content.ReadAsByteArrayAsync(Cancel));
        Assert.Equal(300, api.Get<FakeMedia>().SizeAsked);
        Assert.Equal([1], api.Get<FakeMedia>().ScopeAsked!.RootIds);
        Assert.Equal(HttpStatusCode.NotFound, (await ann.GetAsync("/api/media/covers/none")).StatusCode);
    }

    [Fact]
    public async Task AnAccountOnNoFolderIsAskedForNone()
    {
        var (api, ann) = await SignedInAsync("ann", AccountRoles.Stream, []);
        await using var _ = api;

        await ann.GetAsync("/api/media/songs/so-1/stream");

        Assert.Empty(api.Get<FakeMedia>().ScopeAsked!.RootIds!);
    }
}
