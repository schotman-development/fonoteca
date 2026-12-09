using System.Net;
using Fonoteca.Acquisition.Download;
using Fonoteca.Listening.Accounts;

namespace Fonoteca.WebApi.Tests;

public sealed class DownloadEndpointTests(Postgres postgres)
{
    private const string Job = "11111111-1111-1111-1111-111111111111";

    private async Task<(WebApiUnderTest Api, Browser Admin)> SignedInAdminAsync()
    {
        var api = await WebApiUnderTest.StartAsync(postgres);
        await api.AddAsync("root", AccountRoles.Admin);
        var admin = api.OpenBrowser();
        await admin.SignInAsync("root");
        return (api, admin);
    }

    [Fact]
    public async Task OnlyAnAdministratorMayUseDownloads()
    {
        await using var api = await WebApiUnderTest.StartAsync(postgres);
        await api.AddAsync("ann", AccountRoles.Stream | AccountRoles.Settings);
        var ann = api.OpenBrowser();
        await ann.SignInAsync("ann");

        Assert.Equal(HttpStatusCode.Forbidden, (await ann.GetAsync("/api/downloads/providers")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ann.GetAsync("/api/downloads")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ann.PostAsync("/api/downloads", new { providerId = "qobuz", albumId = "al-1" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ann.PostAsync($"/api/downloads/{Job}/answer", new { fileAnyway = true })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ann.DeleteAsync($"/api/downloads/{Job}")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.OpenBrowser().GetAsync("/api/downloads")).StatusCode);
    }

    [Fact]
    public async Task AnAdministratorSearchesStartsAndAnswers()
    {
        var (api, admin) = await SignedInAdminAsync();
        await using var _ = api;

        Assert.Equal("qobuz", (await Browser.ReadAsync(await admin.GetAsync("/api/downloads/providers")))[0].GetProperty("id").GetString());
        Assert.Equal("al-1", (await Browser.ReadAsync(await admin.GetAsync("/api/downloads/providers/qobuz/albums?query=title")))[0].GetProperty("id").GetString());
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/downloads/providers/qobuz/albums/al-1")).StatusCode);

        var started = await admin.PostAsync("/api/downloads", new { providerId = "qobuz", albumId = "al-1" });
        Assert.Equal(HttpStatusCode.Accepted, started.StatusCode);
        Assert.Equal($"/api/downloads/{Job}", started.Headers.Location!.ToString());

        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync($"/api/downloads/{Job}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PostAsync($"/api/downloads/{Job}/answer", new { fileAnyway = true })).StatusCode);
        Assert.Equal([true], api.Get<FakeDownloads>().Answers);
    }

    [Fact]
    public async Task RefusalsKeepTheirMeaning()
    {
        var (api, admin) = await SignedInAdminAsync();
        await using var _ = api;

        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync("/api/downloads/providers/other/albums?query=x")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync("/api/downloads/providers/qobuz/albums")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync($"/api/downloads/providers/qobuz/albums?query={new string('x', 201)}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadGateway, (await admin.GetAsync("/api/downloads/providers/broken/albums?query=x")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync("/api/downloads/providers/qobuz/albums/al-9")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsync("/api/downloads", new { providerId = "qobuz" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsync("/api/downloads", new { providerId = "other", albumId = "al-1" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsync("/api/downloads", new { providerId = "qobuz", albumId = "al-9" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsync("/api/downloads", new { providerId = "qobuz", albumId = "busy" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/downloads/{Guid.Empty}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsync($"/api/downloads/{Guid.Empty}/answer", new { fileAnyway = false })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.DeleteAsync($"/api/downloads/{Guid.Empty}")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.DeleteAsync($"/api/downloads/{Job}")).StatusCode);
    }
}
