using System.Net;
using System.Net.Http.Headers;
using Fonoteca.Listening.Accounts;

namespace Fonoteca.WebApi.Tests;

public sealed class WebApiTests(Postgres postgres)
{
    private const AccountRoles Everything = (AccountRoles)127;

    private static readonly string[] StreamRole = ["stream"];

    private static readonly string[] UnknownRole = ["wizard"];

    private static readonly int[] FirstRoot = [1];

    private static readonly int[] UnknownRoot = [9];

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task SigningInSetsAHttpOnlySameSiteCookieAndTheSessionNamesTheAccount()
    {
        await using var api = await WebApiUnderTest.StartAsync(postgres);
        await api.AddAsync("ann", AccountRoles.Stream | AccountRoles.Settings);
        var browser = api.OpenBrowser();
        Assert.Equal(HttpStatusCode.Unauthorized, (await browser.GetAsync("/api/account")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await browser.SignInAsync("ann", "wrong")).StatusCode);

        var response = await browser.SignInAsync("ann");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("httponly", browser.SetCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", browser.SetCookie, StringComparison.OrdinalIgnoreCase);
        var account = await Browser.ReadAsync(await browser.GetAsync("/api/account"));
        Assert.Equal("ann", account.GetProperty("username").GetString());
        Assert.Equal(["settings", "stream"], account.GetProperty("roles").EnumerateArray().Select(role => role.GetString()).Order());
        Assert.DoesNotContain("password", account.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task EveryRequestOfASessionSendsItsCookieAgainSoTheBrowserKeepsItAsLongAsTheServerDoes()
    {
        await using var api = await WebApiUnderTest.StartAsync(postgres);
        await api.AddAsync("ann", Everything);
        var browser = api.OpenBrowser();
        await browser.SignInAsync("ann");
        var first = browser.SetCookie;
        browser.ForgetSetCookie();

        await browser.GetAsync("/api/account");

        Assert.NotNull(browser.SetCookie);
        Assert.Equal(first!.Split(';')[0], browser.SetCookie.Split(';')[0]);
    }

    [Fact]
    public async Task SigningOutEndsTheSessionEvenForAnotherCopyOfTheCookie()
    {
        await using var api = await WebApiUnderTest.StartAsync(postgres);
        await api.AddAsync("ann", Everything);
        var browser = api.OpenBrowser();
        await browser.SignInAsync("ann");
        var kept = browser.Cookie;

        Assert.Equal(HttpStatusCode.NoContent, (await browser.DeleteAsync("/api/session")).StatusCode);

        var stolen = api.OpenBrowser();
        Assert.Equal(
            HttpStatusCode.Unauthorized,
            (await stolen.SendAsync(HttpMethod.Get, "/api/account", null, request => request.Headers.Add("Cookie", kept))).StatusCode);
    }

    [Fact]
    public async Task FiveWrongPasswordsLockTheRightOneOutForAWhile()
    {
        await using var api = await WebApiUnderTest.StartAsync(postgres);
        await api.AddAsync("ann", Everything);
        var browser = api.OpenBrowser();
        for (var attempt = 0; attempt < SignInLimiter.MaximumFailures; attempt++)
        {
            await browser.SignInAsync("ann", "wrong");
        }

        Assert.Equal(HttpStatusCode.Unauthorized, (await browser.SignInAsync("ann")).StatusCode);
    }

    [Fact]
    public async Task AnApiKeyIsNotASessionAndAForeignSiteCannotChangeAnything()
    {
        await using var api = await WebApiUnderTest.StartAsync(postgres);
        await api.AddAsync("ann", Everything);
        var browser = api.OpenBrowser();
        await browser.SignInAsync("ann");
        var key = (await Browser.ReadAsync(await browser.PostAsync("/api/account/api-keys", new { name = "phone" }))).GetProperty("key").GetString()!;

        var keyOnly = api.OpenBrowser();
        Assert.Equal(
            HttpStatusCode.Unauthorized,
            (await keyOnly.SendAsync(HttpMethod.Get, "/api/account", null, request => request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key))).StatusCode);

        var crossSite = await browser.SendAsync(HttpMethod.Post, "/api/account/api-keys", new { name = "evil" }, request => request.Headers.Add("Origin", "https://evil.test"));
        Assert.Equal(HttpStatusCode.Forbidden, crossSite.StatusCode);
        var fetchSite = await browser.SendAsync(HttpMethod.Delete, "/api/session", null, request => request.Headers.Add("Sec-Fetch-Site", "cross-site"));
        Assert.Equal(HttpStatusCode.Forbidden, fetchSite.StatusCode);
        var sameSite = await browser.SendAsync(HttpMethod.Post, "/api/account/api-keys", new { name = "fine" }, request => request.Headers.Add("Origin", "http://localhost"));
        Assert.Equal(HttpStatusCode.Created, sameSite.StatusCode);
    }

    [Fact]
    public async Task ChangingThePasswordTakesTheCurrentOneEndsOtherSessionsAndKeepsThisOneIn()
    {
        await using var api = await WebApiUnderTest.StartAsync(postgres);
        await api.AddAsync("ann", Everything);
        var here = api.OpenBrowser();
        var elsewhere = api.OpenBrowser();
        await here.SignInAsync("ann");
        await elsewhere.SignInAsync("ann");

        Assert.Equal(HttpStatusCode.Forbidden, (await here.PutAsync("/api/account/password", new { current = "wrong", @new = "fresh" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await here.PutAsync("/api/account/password", new { current = WebApiUnderTest.Password, @new = "" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await here.PutAsync("/api/account/password", new { current = WebApiUnderTest.Password, @new = "fresh" })).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await here.GetAsync("/api/account")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await elsewhere.GetAsync("/api/account")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await api.OpenBrowser().SignInAsync("ann", "fresh")).StatusCode);
    }

    [Fact]
    public async Task AnAdministratorSettingTheirOwnPasswordThroughTheAdminRouteStaysIn()
    {
        await using var api = await WebApiUnderTest.StartAsync(postgres);
        await api.AddAsync("boss", Everything);
        var here = api.OpenBrowser();
        var elsewhere = api.OpenBrowser();
        await here.SignInAsync("boss");
        await elsewhere.SignInAsync("boss");

        Assert.Equal(HttpStatusCode.NoContent, (await here.PutAsync("/api/accounts/boss/password", new { password = "fresh" })).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await here.GetAsync("/api/account")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await elsewhere.GetAsync("/api/account")).StatusCode);
    }

    [Fact]
    public async Task ApiKeysAreShownOnceListedWithoutTheKeyAndRevoked()
    {
        await using var api = await WebApiUnderTest.StartAsync(postgres);
        await api.AddAsync("ann", Everything);
        var browser = api.OpenBrowser();
        await browser.SignInAsync("ann");

        Assert.Equal(HttpStatusCode.BadRequest, (await browser.PostAsync("/api/account/api-keys", new { name = " " })).StatusCode);
        var made = await Browser.ReadAsync(await browser.PostAsync("/api/account/api-keys", new { name = "phone" }));
        var key = made.GetProperty("key").GetString()!;
        var listed = await (await browser.GetAsync("/api/account/api-keys")).Content.ReadAsStringAsync(Cancel);

        Assert.StartsWith("fk_", key, StringComparison.Ordinal);
        Assert.Contains("phone", listed, StringComparison.Ordinal);
        Assert.DoesNotContain(key, listed, StringComparison.Ordinal);
        Assert.NotNull(await api.Get<IAccountAuthentication>().FindByApiKeyAsync(key, Cancel));

        Assert.Equal(HttpStatusCode.NoContent, (await browser.DeleteAsync("/api/account/api-keys/" + made.GetProperty("id").GetString())).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await browser.DeleteAsync("/api/account/api-keys/nothing")).StatusCode);
        Assert.Null(await api.Get<IAccountAuthentication>().FindByApiKeyAsync(key, Cancel));
    }

    [Fact]
    public async Task APictureIsKeptWhenItIsOneTooBigOrNotOneIsRefusedAndAnotherAccountMayLookAtIt()
    {
        await using var api = await WebApiUnderTest.StartAsync(postgres);
        await api.AddAsync("ann", Everything);
        await api.AddAsync("bob", AccountRoles.Stream);
        var ann = api.OpenBrowser();
        await ann.SignInAsync("ann");

        Assert.Equal(HttpStatusCode.UnsupportedMediaType, (await ann.PutAsync("/api/account/avatar", new ByteArrayContent("<svg/>"u8.ToArray()))).StatusCode);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, (await ann.PutAsync("/api/account/avatar", new ByteArrayContent(new byte[1024 * 1024 + 1]))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await ann.PutAsync("/api/account/avatar", new ByteArrayContent(WebApiUnderTest.Png))).StatusCode);

        var bob = api.OpenBrowser();
        await bob.SignInAsync("bob");
        var picture = await bob.GetAsync("/api/accounts/ann/avatar");
        Assert.Equal("image/png", picture.Content.Headers.ContentType!.MediaType);
        Assert.Equal(WebApiUnderTest.Png, await picture.Content.ReadAsByteArrayAsync(Cancel));
        Assert.Equal(HttpStatusCode.NotFound, (await bob.GetAsync("/api/accounts/bob/avatar")).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await ann.DeleteAsync("/api/account/avatar")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.GetAsync("/api/accounts/ann/avatar")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.OpenBrowser().GetAsync("/api/accounts/ann/avatar")).StatusCode);
    }

    [Fact]
    public async Task ListenBrainzIsLinkedImportedFromAndUnlinked()
    {
        await using var api = await WebApiUnderTest.StartAsync(postgres);
        await api.AddAsync("ann", Everything);
        var browser = api.OpenBrowser();
        await browser.SignInAsync("ann");

        Assert.Equal(HttpStatusCode.NotFound, (await browser.GetAsync("/api/account/listenbrainz")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await browser.PostAsync("/api/account/listenbrainz/import")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await browser.PutAsync("/api/account/listenbrainz", new { token = " " })).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await browser.PutAsync("/api/account/listenbrainz", new { token = "nope" })).StatusCode);

        var link = await Browser.ReadAsync(await browser.PutAsync("/api/account/listenbrainz", new { token = FakeListenBrainz.GoodToken }));
        Assert.Equal("lb_ann", link.GetProperty("user").GetString());
        var imported = await Browser.ReadAsync(await browser.PostAsync("/api/account/listenbrainz/import"));
        Assert.Equal(8, imported.GetProperty("playsAdded").GetInt32());

        Assert.Equal(HttpStatusCode.NoContent, (await browser.DeleteAsync("/api/account/listenbrainz")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await browser.GetAsync("/api/account/listenbrainz")).StatusCode);
    }

    [Fact]
    public async Task OnlyAnAdministratorAdministersAccountsAndMayGiveBackAllTheFolders()
    {
        await using var api = await WebApiUnderTest.StartAsync(postgres);
        await api.AddAsync("boss", Everything);
        await api.AddAsync("ann", AccountRoles.Stream | AccountRoles.Settings);
        var ann = api.OpenBrowser();
        await ann.SignInAsync("ann");
        Assert.Equal(HttpStatusCode.Forbidden, (await ann.GetAsync("/api/accounts")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ann.DeleteAsync("/api/accounts/boss")).StatusCode);

        var boss = api.OpenBrowser();
        await boss.SignInAsync("boss");
        var added = await boss.PostAsync(
            "/api/accounts",
            new { username = "cy", password = "pw", settings = new { roles = StreamRole, email = "cy@example.test", maximumBitRateKbps = 128, musicRootIds = FirstRoot } });
        Assert.Equal(HttpStatusCode.NoContent, added.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await boss.PostAsync("/api/accounts", new { username = "CY", password = "pw" })).StatusCode);
        Assert.Equal([1], (await api.Accounts.FindAsync("cy", Cancel))!.MusicRootIds);

        Assert.Equal(HttpStatusCode.NotFound, (await boss.PutAsync("/api/accounts/cy", new { roles = StreamRole, musicRootIds = UnknownRoot })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await boss.PutAsync("/api/accounts/cy", new { roles = UnknownRole })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await boss.PutAsync("/api/accounts/cy", new { roles = StreamRole, musicRootIds = (int[]?)null })).StatusCode);
        Assert.Null((await api.Accounts.FindAsync("cy", Cancel))!.MusicRootIds);

        Assert.Equal(HttpStatusCode.NoContent, (await boss.PutAsync("/api/accounts/cy/password", new { password = "other" })).StatusCode);
        Assert.NotNull(await api.Get<IAccountAuthentication>().VerifyPasswordAsync("cy", "other", Cancel));
        Assert.Equal(HttpStatusCode.Conflict, (await boss.DeleteAsync("/api/accounts/boss")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await boss.DeleteAsync("/api/accounts/cy")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await boss.DeleteAsync("/api/accounts/cy")).StatusCode);
    }

    [Fact]
    public async Task EveryoneSeesTheScanButOnlyAnAdministratorOrSettingsStartsOne()
    {
        await using var api = await WebApiUnderTest.StartAsync(postgres);
        await api.AddAsync("ann", AccountRoles.Stream, [1]);
        await api.AddAsync("sue", AccountRoles.Settings);
        var ann = api.OpenBrowser();
        await ann.SignInAsync("ann");
        var status = await Browser.ReadAsync(await ann.GetAsync("/api/library/scan"));
        Assert.Equal(1, status.GetProperty("songCount").GetInt32());

        Assert.Equal(HttpStatusCode.Forbidden, (await ann.PostAsync("/api/library/scan")).StatusCode);
        Assert.Equal(0, api.Scan.Started);

        var sue = api.OpenBrowser();
        await sue.SignInAsync("sue");
        Assert.True((await Browser.ReadAsync(await sue.PostAsync("/api/library/scan"))).GetProperty("isScanning").GetBoolean());
        Assert.Equal(1, api.Scan.Started);
    }
}
