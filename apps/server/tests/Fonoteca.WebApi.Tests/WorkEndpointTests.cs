using System.Net;
using System.Text.Json;
using Fonoteca.Library.Browsing;
using Fonoteca.Library.Catalogue;
using Fonoteca.Library.Works;
using Fonoteca.Listening.Accounts;

namespace Fonoteca.WebApi.Tests;

public sealed class WorkEndpointTests(Postgres postgres)
{
    private async Task<(WebApiUnderTest Api, Browser Ann, FakeWorks Works)> StartAsync()
    {
        var api = await WebApiUnderTest.StartAsync(postgres);
        await api.AddAsync("ann", AccountRoles.Stream, [2]);
        var ann = api.OpenBrowser();
        await ann.SignInAsync("ann");
        return (api, ann, api.Get<FakeWorks>());
    }

    [Fact]
    public async Task TheWorksListIsAskedWithinTheCallersFoldersWithTheTextSortAndPageAndAnswersTheShapeTheAdminReads()
    {
        var (api, ann, works) = await StartAsync();
        await using var _ = api;

        var response = await ann.GetAsync("/api/library/works?q=kingfish&sort=mostRecordings&offset=5&count=7");
        var body = await Browser.ReadAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal([2], works.WorkQuery!.Scope.RootIds);
        Assert.Equal(("kingfish", WorkSort.MostRecordings, 5, 7), (works.WorkQuery.Text, works.WorkQuery.Sort, works.WorkQuery.Offset, works.WorkQuery.Count));
        var entry = body.GetProperty("items")[0];
        Assert.Equal("Kingfish Suite", entry.GetProperty("title").GetString());
        Assert.Equal(2, entry.GetProperty("recordingCount").GetInt32());
        Assert.Equal("Suite", entry.GetProperty("kind").GetString());
        Assert.Equal("Randy Newman", entry.GetProperty("writers")[0].GetString());
        Assert.Equal(1, body.GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task AWorkOpensWithItsCreditsAndRecordingsAndAnUnknownOneIsRefused()
    {
        var (api, ann, _) = await StartAsync();
        await using var _ = api;

        var found = await Browser.ReadAsync(await ann.GetAsync("/api/library/works/wk-1"));

        Assert.Equal("Kingfish Suite", found.GetProperty("entry").GetProperty("title").GetString());
        Assert.Equal("Composer", found.GetProperty("credits")[0].GetProperty("role").GetString());
        Assert.Equal("so-1", found.GetProperty("recordings")[0].GetProperty("songId").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await ann.GetAsync("/api/library/works/wk-none")).StatusCode);
    }

    [Fact]
    public async Task TheComposersListCarriesTheCallersFollowsAndTheShowAndSortTheAdminSends()
    {
        var (api, ann, works) = await StartAsync();
        await using var _ = api;
        await ann.PostAsync("/api/follows", new { name = "Randy Newman" });

        var response = await ann.GetAsync("/api/library/composers?q=newman&show=Following&sort=MostAlbums&count=10");
        var body = await Browser.ReadAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var asked = works.ComposerQuery!;
        Assert.Equal([2], asked.Scope.RootIds);
        Assert.Equal(("newman", ComposerShow.Following, ComposerSort.MostAlbums, 10), (asked.Text, asked.Show, asked.Sort, asked.Count));
        Assert.Equal(["Randy Newman"], asked.FollowedNames);
        var entry = body.GetProperty("items")[0];
        Assert.Equal("ar-1", entry.GetProperty("id").GetString());
        Assert.Equal(JsonValueKind.Null, entry.GetProperty("born").ValueKind);
        Assert.Equal(1, entry.GetProperty("albumCount").GetInt32());
    }

    [Fact]
    public async Task AComposerOpensWithItsWorksAndAlbumsAndRefusesWhatIsNotNamed()
    {
        var (api, ann, _) = await StartAsync();
        await using var _ = api;

        var found = await Browser.ReadAsync(await ann.GetAsync("/api/library/composers/ar-1"));

        Assert.Equal("Randy Newman", found.GetProperty("entry").GetProperty("name").GetString());
        Assert.Equal("Kingfish Suite", found.GetProperty("works")[0].GetProperty("title").GetString());
        Assert.Equal(JsonValueKind.Array, found.GetProperty("albums").ValueKind);
        Assert.Equal(HttpStatusCode.NotFound, (await ann.GetAsync("/api/library/composers/ar-none")).StatusCode);
    }

    [Fact]
    public async Task ABadSortOrShowOrAnOverlongTextIsRefused()
    {
        var (api, ann, _) = await StartAsync();
        await using var _ = api;

        foreach (var path in new[]
        {
            "/api/library/works?sort=nonsense", "/api/library/works?q=" + new string('a', 201),
            "/api/library/composers?show=AlbumArtists", "/api/library/composers?sort=3",
        })
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await ann.GetAsync(path)).StatusCode);
        }
    }

    [Fact]
    public async Task NobodyUnsignedMayRead()
    {
        await using var api = await WebApiUnderTest.StartAsync(postgres);
        var stranger = api.OpenBrowser();

        Assert.Equal(HttpStatusCode.Unauthorized, (await stranger.GetAsync("/api/library/works")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await stranger.GetAsync("/api/library/composers")).StatusCode);
    }
}
