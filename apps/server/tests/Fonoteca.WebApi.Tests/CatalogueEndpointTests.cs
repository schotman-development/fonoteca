using System.Net;
using Fonoteca.Library.Catalogue;
using Fonoteca.Library.Catalogue.MusicBrainz;
using Fonoteca.Listening.Accounts;

namespace Fonoteca.WebApi.Tests;

public sealed class CatalogueEndpointTests(Postgres postgres)
{
    private async Task<(WebApiUnderTest Api, Browser Ann, FakeCatalogue Catalogue)> StartAsync(IReadOnlyList<int>? roots = null)
    {
        var api = await WebApiUnderTest.StartAsync(postgres);
        await api.AddAsync("ann", AccountRoles.Stream, roots);
        var ann = api.OpenBrowser();
        await ann.SignInAsync("ann");
        return (api, ann, api.Get<FakeCatalogue>());
    }

    [Fact]
    public async Task EveryReadIsMadeWithinTheFoldersOfTheAccountThatAsked()
    {
        var (api, ann, catalogue) = await StartAsync([2]);
        await using var _ = api;

        foreach (var path in new[]
        {
            "/api/library/artists", "/api/library/artists/ar-1", "/api/library/albums", "/api/library/songs", "/api/library/folders",
            "/api/library/folders/fo-1", "/api/library/files/so-1", "/api/library/search?q=a", "/api/library/summary",
        })
        {
            await ann.GetAsync(path);
        }

        Assert.Equal(9, catalogue.Scopes.Count);
        Assert.All(catalogue.Scopes, scope => Assert.Equal([2], scope.RootIds));
    }

    [Fact]
    public async Task TheCalendarDefaultsToAMonthBackAndHalfAYearAheadAndCarriesTheAccountsFollowsAndWants()
    {
        var (api, ann, catalogue) = await StartAsync([2]);
        await using var _ = api;

        var response = await ann.GetAsync("/api/library/releases");
        var body = await Browser.ReadAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var asked = catalogue.CalendarAsked!;
        Assert.Equal((new DateOnly(2026, 11, 12), new DateOnly(2027, 6, 8), new DateOnly(2026, 12, 10)), (asked.From, asked.To, asked.Today));
        Assert.Equal([2], asked.Scope.RootIds);
        Assert.Equal(new WantedRelease("Artist", "Title"), Assert.Single(asked.Wanted));
        Assert.Equal(2, body.GetProperty("artistsNotYetAsked").GetInt32());
        Assert.Equal("Debut", body.GetProperty("releases")[0].GetProperty("title").GetString());
        Assert.Equal("2026-11-12", body.GetProperty("releases")[0].GetProperty("date").GetString());
    }

    [Fact]
    public async Task TheCalendarTakesADateSpanAndRefusesWhatIsNotOne()
    {
        var (api, ann, catalogue) = await StartAsync();
        await using var _ = api;

        Assert.Equal(HttpStatusCode.OK, (await ann.GetAsync("/api/library/releases?from=2026-12-01&to=2026-12-31")).StatusCode);
        Assert.Equal((new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31)), (catalogue.CalendarAsked!.From, catalogue.CalendarAsked.To));
        foreach (var path in new[]
        {
            "/api/library/releases?from=yesterday", "/api/library/releases?to=2026-13-01", "/api/library/releases?from=2026-12-31&to=2026-12-01",
            "/api/library/releases?from=2020-01-01&to=2026-12-31",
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

        foreach (var path in new[] { "/api/library/artists", "/api/library/albums", "/api/library/songs", "/api/library/search?q=a", "/api/library/summary", "/api/library/folders", "/api/library/releases" })
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await stranger.GetAsync(path)).StatusCode);
        }
    }

    [Fact]
    public async Task ParametersAreParsedByNameAndPagesAreClamped()
    {
        var (api, ann, catalogue) = await StartAsync();
        await using var _ = api;

        await ann.GetAsync("/api/library/albums?q=blue&health=noCover&status=duplicate&sort=name&offset=-5&count=100000");
        var albums = catalogue.AlbumQuery!;
        await ann.GetAsync("/api/library/artists?show=following&sort=mostAlbums&count=0");
        var artists = catalogue.ArtistQuery!;
        await ann.GetAsync("/api/library/search?q=so&kind=work");

        Assert.Equal(("blue", AlbumHealth.NoCover, AlbumStatus.Duplicate, AlbumSort.Name, 0, Paging.MostPerPage),
            (albums.Text, albums.Health, albums.Status, albums.Sort, albums.Offset, albums.Count));
        Assert.Equal((ArtistShow.Following, ArtistSort.MostAlbums), (artists.Show, artists.Sort));
        Assert.True(artists.Count >= 1);
        Assert.Equal([SearchKind.Work], catalogue.Search!.Kinds);
    }

    [Fact]
    public async Task ABadValueTextOrNothingToSearchForIsAnswered()
    {
        var (api, ann, catalogue) = await StartAsync();
        await using var _ = api;

        Assert.Equal(HttpStatusCode.BadRequest, (await ann.GetAsync("/api/library/albums?health=sideways")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await ann.GetAsync("/api/library/albums?status=99")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await ann.GetAsync("/api/library/albums?status=DUPLICATE")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await ann.GetAsync($"/api/library/songs?q={new string('a', 201)}")).StatusCode);
        Assert.Equal(0, (await Browser.ReadAsync(await ann.GetAsync("/api/library/search?q=%20"))).GetArrayLength());
        Assert.Null(catalogue.Search);
    }

    [Fact]
    public async Task AnArtistIsFollowedWhereTheAccountFollowsTheNameAndOnlyThen()
    {
        var (api, ann, _) = await StartAsync();
        await using var _ = api;
        var bob = await OtherAsync(api);

        await ann.PostAsync("/api/follows", new { name = "Björk" });

        var seenByAnn = await Browser.ReadAsync(await ann.GetAsync("/api/library/artists/ar-1"));
        var seenByBob = await Browser.ReadAsync(await bob.GetAsync("/api/library/artists/ar-1"));
        Assert.True(seenByAnn.GetProperty("entry").GetProperty("isFollowed").GetBoolean());
        Assert.False(seenByBob.GetProperty("entry").GetProperty("isFollowed").GetBoolean());
        Assert.Equal("Unavailable", seenByAnn.GetProperty("facts").GetProperty("state").GetString());
    }

    [Fact]
    public async Task TheDiscographyIsAskedWithWhatTheAccountWantsAndABiographyNamesItsSourceAndLicence()
    {
        var (api, ann, catalogue) = await StartAsync();
        await using var _ = api;

        var releases = await ann.GetAsync("/api/library/artists/ar-1/releases");
        var biography = await Browser.ReadAsync(await ann.GetAsync("/api/library/artists/ar-1/biography"));

        Assert.Equal(HttpStatusCode.OK, releases.StatusCode);
        Assert.Equal(new WantedRelease("Artist", "Title"), Assert.Single(catalogue.WantedAsked!));
        var source = biography.GetProperty("source");
        Assert.Equal("Wikipedia", source.GetProperty("name").GetString());
        Assert.Equal("CC BY-SA 4.0", source.GetProperty("licence").GetString());
        Assert.Equal("Icelandic.", biography.GetProperty("text").GetString());
    }

    [Fact]
    public async Task WhatIsNotThereIsNotFound()
    {
        var (api, ann, _) = await StartAsync();
        await using var _ = api;

        foreach (var path in new[]
        {
            "/api/library/artists/ar-9", "/api/library/artists/ar-9/releases", "/api/library/artists/ar-9/biography", "/api/library/albums/al-9",
            "/api/library/albums/al-9/editions", "/api/library/albums/al-9/credits", "/api/library/albums/al-9/tags", "/api/library/folders/fo-9", "/api/library/files/so-9",
        })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await ann.GetAsync(path)).StatusCode);
        }
    }

    private static async Task<Browser> OtherAsync(WebApiUnderTest api)
    {
        await api.AddAsync("bob", AccountRoles.Stream);
        var bob = api.OpenBrowser();
        await bob.SignInAsync("bob");
        return bob;
    }
}
