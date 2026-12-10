using System.Net;
using Fonoteca.Listening.Accounts;

namespace Fonoteca.WebApi.Tests;

public sealed class PluginEndpointTests(Postgres postgres)
{
    [Fact]
    public async Task OnlyAnAdministratorMayUsePlugins()
    {
        await using var api = await WebApiUnderTest.StartAsync(postgres);
        await api.AddAsync("ann", AccountRoles.Stream | AccountRoles.Settings);
        var ann = api.OpenBrowser();
        await ann.SignInAsync("ann");

        Assert.Equal(HttpStatusCode.Forbidden, (await ann.GetAsync("/api/plugins")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ann.PutAsync("/api/plugins/sample/enabled", new { isEnabled = true })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ann.PutAsync("/api/plugins/sample/settings", new { values = new { greeting = "x" } })).StatusCode);
        Assert.False(api.Get<FakePlugins>().IsEnabled);
        Assert.Empty(api.Get<FakePlugins>().Kept);
    }

    [Fact]
    public async Task AnAdministratorListsEnablesAndSetsSettingsAndNeverSeesASecret()
    {
        await using var api = await WebApiUnderTest.StartAsync(postgres);
        await api.AddAsync("root", AccountRoles.Admin);
        var admin = api.OpenBrowser();
        await admin.SignInAsync("root");

        Assert.Equal(HttpStatusCode.NoContent, (await admin.PutAsync("/api/plugins/sample/enabled", new { isEnabled = true })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PutAsync("/api/plugins/sample/settings", new { values = new { greeting = "hi", token = "s3cret" } })).StatusCode);

        var listed = await Browser.ReadAsync(await admin.GetAsync("/api/plugins"));
        Assert.Equal("No such assembly", listed[0].GetProperty("error").GetString());
        Assert.True(listed[1].GetProperty("isEnabled").GetBoolean());
        var settings = listed[1].GetProperty("settings");
        Assert.Equal("hi", settings[0].GetProperty("value").GetString());
        Assert.True(settings[1].GetProperty("isSet").GetBoolean());
        Assert.DoesNotContain("s3cret", listed.GetRawText(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task RefusalsKeepTheirMeaning()
    {
        await using var api = await WebApiUnderTest.StartAsync(postgres);
        await api.AddAsync("root", AccountRoles.Admin);
        var admin = api.OpenBrowser();
        await admin.SignInAsync("root");

        Assert.Equal(HttpStatusCode.NotFound, (await admin.PutAsync("/api/plugins/other/enabled", new { isEnabled = true })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PutAsync("/api/plugins/other/settings", new { values = new { greeting = "x" } })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsync("/api/plugins/sample/settings", new { values = new { nothing = "x" } })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsync("/api/plugins/sample/settings", new { })).StatusCode);
    }
}
