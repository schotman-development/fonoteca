using System.Net;
using Fonoteca.Listening.Accounts;
using Fonoteca.Listening.ListenBrainz;

namespace Fonoteca.WebApi.Tests;

/// <summary>The refusals and edges of the API that its first tests leave out.</summary>
public sealed class WebApiRefusalTests(Postgres postgres)
{
    private const AccountRoles Everything = (AccountRoles)127;

    private static readonly string[] StreamRole = ["stream"];

    private static readonly string[] AdminRole = ["admin"];

    private static readonly string[] UnknownRole = ["wizard"];

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    public static TheoryData<string, string> ClosedRoutes => new()
    {
        { "GET", "/api/account" },
        { "PUT", "/api/account/password" },
        { "GET", "/api/account/api-keys" },
        { "POST", "/api/account/api-keys" },
        { "DELETE", "/api/account/api-keys/x" },
        { "PUT", "/api/account/avatar" },
        { "DELETE", "/api/account/avatar" },
        { "GET", "/api/accounts/ann/avatar" },
        { "GET", "/api/account/listenbrainz" },
        { "PUT", "/api/account/listenbrainz" },
        { "DELETE", "/api/account/listenbrainz" },
        { "POST", "/api/account/listenbrainz/import" },
        { "GET", "/api/accounts" },
        { "POST", "/api/accounts" },
        { "PUT", "/api/accounts/ann" },
        { "PUT", "/api/accounts/ann/password" },
        { "DELETE", "/api/accounts/ann" },
        { "GET", "/api/library/scan" },
        { "POST", "/api/library/scan" },
    };

    [Theory]
    [MemberData(nameof(ClosedRoutes))]
    public async Task EveryRouteButSigningInIsClosedToAVisitorWithNoSession(string method, string path)
    {
        await using var api = await WebApiUnderTest.StartAsync(postgres);

        var response = await api.OpenBrowser().SendAsync(new HttpMethod(method), path, method is "GET" or "DELETE" ? null : new { });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData(null, "pw")]
    [InlineData("", "pw")]
    [InlineData("ann", null)]
    [InlineData("ann", "")]
    public async Task SigningInNeedsBothANameAndAPassword(string? username, string? password)
    {
        await using var api = await WebApiUnderTest.StartAsync(postgres);
        await api.AddAsync("ann", Everything);

        var response = await api.OpenBrowser().PostAsync("/api/session", new { username, password });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task TheSessionIsReadWithoutTheGuardAndSigningOutClearsTheCookie()
    {
        await using var api = await WebApiUnderTest.StartAsync(postgres);
        await api.AddAsync("ann", Everything);
        var browser = api.OpenBrowser();
        Assert.Equal(HttpStatusCode.Unauthorized, (await browser.GetAsync("/api/session")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await browser.DeleteAsync("/api/session")).StatusCode);

        await browser.SignInAsync("ann");
        Assert.Equal("ann", (await Browser.ReadAsync(await browser.GetAsync("/api/session"))).GetProperty("username").GetString());
        await browser.DeleteAsync("/api/session");

        Assert.EndsWith("=", browser.SetCookie!.Split(';')[0], StringComparison.Ordinal);
        Assert.Null(browser.Cookie);
        Assert.Equal(HttpStatusCode.Unauthorized, (await browser.GetAsync("/api/session")).StatusCode);
    }

    [Fact]
    public async Task ASessionCookieIsScopedToTheApi()
    {
        await using var api = await WebApiUnderTest.StartAsync(postgres);
        await api.AddAsync("ann", Everything);
        var browser = api.OpenBrowser();

        await browser.SignInAsync("ann");

        Assert.Contains("path=/api", browser.SetCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("max-age=", browser.SetCookie, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("Sec-Fetch-Site", "same-origin", HttpStatusCode.Created)]
    [InlineData("Sec-Fetch-Site", "none", HttpStatusCode.Created)]
    [InlineData("Sec-Fetch-Site", "same-site", HttpStatusCode.Forbidden)]
    [InlineData("Sec-Fetch-Site", "cross-site", HttpStatusCode.Forbidden)]
    [InlineData("Origin", "http://localhost", HttpStatusCode.Created)]
    [InlineData("Origin", "http://localhost:81", HttpStatusCode.Forbidden)]
    [InlineData("Origin", "https://evil.test", HttpStatusCode.Forbidden)]
    [InlineData("Origin", "null", HttpStatusCode.Forbidden)]
    public async Task AChangeIsAllowedFromThisSiteOnly(string header, string value, HttpStatusCode expected)
    {
        await using var api = await WebApiUnderTest.StartAsync(postgres);
        await api.AddAsync("ann", Everything);
        var browser = api.OpenBrowser();
        await browser.SignInAsync("ann");

        var response = await browser.SendAsync(HttpMethod.Post, "/api/account/api-keys", new { name = "k" }, request => request.Headers.Add(header, value));

        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    public async Task ReadingIsAllowedFromAnySiteAndSigningInIsGuardedLikeAnyChange()
    {
        await using var api = await WebApiUnderTest.StartAsync(postgres);
        await api.AddAsync("ann", Everything);
        var browser = api.OpenBrowser();

        var attempt = await browser.SendAsync(
            HttpMethod.Post,
            "/api/session",
            new { username = "ann", password = WebApiUnderTest.Password },
            request => request.Headers.Add("Origin", "https://evil.test"));
        Assert.Equal(HttpStatusCode.Forbidden, attempt.StatusCode);
        Assert.Null(browser.Cookie);

        await browser.SignInAsync("ann");
        var read = await browser.SendAsync(HttpMethod.Get, "/api/account", null, request => request.Headers.Add("Origin", "https://evil.test"));
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
    }

    [Fact]
    public async Task ALockoutIsPerNameAndAlsoLocksTheCorrectPasswordOfThatName()
    {
        await using var api = await WebApiUnderTest.StartAsync(postgres);
        await api.AddAsync("ann", Everything);
        await api.AddAsync("bob", Everything);
        var browser = api.OpenBrowser();
        for (var attempt = 0; attempt < SignInLimiter.MaximumFailures; attempt++)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await browser.SignInAsync("ANN", "wrong")).StatusCode);
        }

        Assert.Equal(HttpStatusCode.Unauthorized, (await browser.SignInAsync("ann")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await browser.SignInAsync("bob")).StatusCode);
    }

    [Fact]
    public async Task FailuresAtSigningInAndAtChangingThePasswordCountTogether()
    {
        await using var api = await WebApiUnderTest.StartAsync(postgres);
        await api.AddAsync("ann", Everything);
        var signedIn = api.OpenBrowser();
        await signedIn.SignInAsync("ann");
        var visitor = api.OpenBrowser();
        for (var attempt = 0; attempt < SignInLimiter.MaximumFailures - 1; attempt++)
        {
            await visitor.SignInAsync("ann", "wrong");
        }

        Assert.Equal(HttpStatusCode.Forbidden, (await signedIn.PutAsync("/api/account/password", new { current = "wrong", @new = "fresh" })).StatusCode);

        Assert.Equal(HttpStatusCode.Forbidden, (await signedIn.PutAsync("/api/account/password", new { current = WebApiUnderTest.Password, @new = "fresh" })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await visitor.SignInAsync("ann")).StatusCode);
    }

    [Fact]
    public async Task ChangingThePasswordNeedsTheSettingsRoleAndAValidNewPassword()
    {
        await using var api = await WebApiUnderTest.StartAsync(postgres);
        await api.AddAsync("ann", AccountRoles.Stream);
        await api.AddAsync("bob", Everything);
        var ann = api.OpenBrowser();
        await ann.SignInAsync("ann");
        Assert.Equal(HttpStatusCode.Forbidden, (await ann.PutAsync("/api/account/password", new { current = WebApiUnderTest.Password, @new = "fresh" })).StatusCode);

        var bob = api.OpenBrowser();
        await bob.SignInAsync("bob");
        foreach (var invalid in new[] { null, "", "a\0b", new string('x', 1025) })
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await bob.PutAsync("/api/account/password", new { current = WebApiUnderTest.Password, @new = invalid })).StatusCode);
        }

        Assert.Equal(HttpStatusCode.NoContent, (await bob.PutAsync("/api/account/password", new { current = WebApiUnderTest.Password, @new = new string('x', 1024) })).StatusCode);
    }

    [Fact]
    public async Task AKeyNameIsTrimmedAtMostAHundredLongWithoutNulAndAccountsHoldTwentyKeys()
    {
        await using var api = await WebApiUnderTest.StartAsync(postgres);
        await api.AddAsync("ann", Everything);
        var browser = api.OpenBrowser();
        await browser.SignInAsync("ann");

        Assert.Equal(HttpStatusCode.BadRequest, (await browser.PostAsync("/api/account/api-keys", new { name = new string('k', 101) })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await browser.PostAsync("/api/account/api-keys", new { name = "a\0b" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await browser.PostAsync("/api/account/api-keys", new { name = (string?)null })).StatusCode);
        var longest = await browser.PostAsync("/api/account/api-keys", new { name = $"  {new string('k', 100)}  " });
        Assert.Equal(HttpStatusCode.Created, longest.StatusCode);
        Assert.StartsWith("/api/account/api-keys/", longest.Headers.Location!.OriginalString, StringComparison.Ordinal);

        for (var made = 1; made < IApiKeys.MostPerAccount; made++)
        {
            Assert.Equal(HttpStatusCode.Created, (await browser.PostAsync("/api/account/api-keys", new { name = $"k{made}" })).StatusCode);
        }

        Assert.Equal(HttpStatusCode.Conflict, (await browser.PostAsync("/api/account/api-keys", new { name = "one more" })).StatusCode);
        var listed = await Browser.ReadAsync(await browser.GetAsync("/api/account/api-keys"));
        Assert.Equal(IApiKeys.MostPerAccount, listed.GetArrayLength());
        Assert.Contains(listed.EnumerateArray(), key => key.GetProperty("name").GetString() == new string('k', 100));
    }

    [Fact]
    public async Task OneAccountCannotRevokeOrListAnothersKeys()
    {
        await using var api = await WebApiUnderTest.StartAsync(postgres);
        await api.AddAsync("ann", Everything);
        await api.AddAsync("bob", Everything);
        var ann = api.OpenBrowser();
        await ann.SignInAsync("ann");
        var made = await Browser.ReadAsync(await ann.PostAsync("/api/account/api-keys", new { name = "phone" }));
        var bob = api.OpenBrowser();
        await bob.SignInAsync("bob");

        Assert.Equal(HttpStatusCode.NotFound, (await bob.DeleteAsync("/api/account/api-keys/" + made.GetProperty("id").GetString())).StatusCode);
        Assert.Equal(0, (await Browser.ReadAsync(await bob.GetAsync("/api/account/api-keys"))).GetArrayLength());

        Assert.NotNull(await api.Get<IAccountAuthentication>().FindByApiKeyAsync(made.GetProperty("key").GetString()!, Cancel));
    }

    [Fact]
    public async Task APictureOfExactlyTheLimitIsKeptAndEachAccountKeepsItsOwn()
    {
        await using var api = await WebApiUnderTest.StartAsync(postgres);
        await api.AddAsync("ann", Everything);
        await api.AddAsync("bob", Everything);
        var ann = api.OpenBrowser();
        await ann.SignInAsync("ann");
        var atTheLimit = new byte[1024 * 1024];
        WebApiUnderTest.Png.CopyTo(atTheLimit, 0);

        Assert.Equal(HttpStatusCode.NoContent, (await ann.PutAsync("/api/account/avatar", new ByteArrayContent(atTheLimit))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await ann.PutAsync("/api/account/avatar", new ByteArrayContent(WebApiUnderTest.Png))).StatusCode);

        var bob = api.OpenBrowser();
        await bob.SignInAsync("bob");
        Assert.Equal(HttpStatusCode.NoContent, (await bob.DeleteAsync("/api/account/avatar")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await bob.GetAsync("/api/accounts/ann/avatar")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.GetAsync("/api/accounts/nobody/avatar")).StatusCode);
    }

    [Fact]
    public async Task EachAccountHasItsOwnListenBrainzLinkAndAKnownTokenIsTrimmed()
    {
        await using var api = await WebApiUnderTest.StartAsync(postgres);
        await api.AddAsync("ann", Everything);
        await api.AddAsync("bob", Everything);
        var ann = api.OpenBrowser();
        await ann.SignInAsync("ann");
        var bob = api.OpenBrowser();
        await bob.SignInAsync("bob");

        var link = await Browser.ReadAsync(await ann.PutAsync("/api/account/listenbrainz", new { token = $"  {FakeListenBrainz.GoodToken}\n" }));

        Assert.Equal("lb_ann", link.GetProperty("user").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await bob.GetAsync("/api/account/listenbrainz")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.PostAsync("/api/account/listenbrainz/import")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await bob.DeleteAsync("/api/account/listenbrainz")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await ann.GetAsync("/api/account/listenbrainz")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await ann.PutAsync("/api/account/listenbrainz", new { token = (string?)null })).StatusCode);
    }

    [Fact]
    public async Task AnAdministratorIsRefusedBadInputAndAnUnknownAccount()
    {
        await using var api = await WebApiUnderTest.StartAsync(postgres);
        await api.AddAsync("boss", Everything);
        var boss = api.OpenBrowser();
        await boss.SignInAsync("boss");

        foreach (var body in new object[]
                 {
                     new { username = " ", password = "pw" },
                     new { username = "a\0b", password = "pw" },
                     new { username = new string('u', 101), password = "pw" },
                     new { username = "cy", password = "" },
                     new { username = "cy", password = "a\0b" },
                     new { username = "cy", password = "pw", settings = new { roles = UnknownRole } },
                     new { username = "cy", password = "pw", settings = new { roles = StreamRole, maximumBitRateKbps = -1 } },
                 })
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await boss.PostAsync("/api/accounts", body)).StatusCode);
        }

        Assert.Single(await api.Accounts.GetAllAsync(Cancel));
        Assert.Equal(HttpStatusCode.NotFound, (await boss.PutAsync("/api/accounts/nobody", new { roles = StreamRole })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await boss.PutAsync("/api/accounts/nobody/password", new { password = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await boss.PutAsync("/api/accounts/boss/password", new { password = "" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await boss.PostAsync("/api/accounts", new { username = new string('u', 100), password = "pw" })).StatusCode);
    }

    [Fact]
    public async Task TheLastAdministratorCannotBeDemotedAndAnAccountListShowsNoSecrets()
    {
        await using var api = await WebApiUnderTest.StartAsync(postgres);
        await api.AddAsync("boss", Everything);
        var boss = api.OpenBrowser();
        await boss.SignInAsync("boss");

        Assert.Equal(HttpStatusCode.Conflict, (await boss.PutAsync("/api/accounts/boss", new { roles = StreamRole })).StatusCode);

        var listed = await (await boss.GetAsync("/api/accounts")).Content.ReadAsStringAsync(Cancel);
        Assert.Contains("boss", listed, StringComparison.Ordinal);
        Assert.DoesNotContain("password", listed, StringComparison.OrdinalIgnoreCase);
        Assert.True((await api.Accounts.FindAsync("boss", Cancel))!.IsAdmin);
    }

    [Fact]
    public async Task OnlyAnAdministratorAddsChangesOrRemovesAccountsOrSetsTheirPasswords()
    {
        await using var api = await WebApiUnderTest.StartAsync(postgres);
        await api.AddAsync("boss", Everything);
        await api.AddAsync("ann", Everything & ~AccountRoles.Admin);
        var ann = api.OpenBrowser();
        await ann.SignInAsync("ann");

        Assert.Equal(HttpStatusCode.Forbidden, (await ann.PostAsync("/api/accounts", new { username = "cy", password = "pw" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ann.PutAsync("/api/accounts/ann", new { roles = AdminRole })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ann.PutAsync("/api/accounts/boss/password", new { password = "pw" })).StatusCode);

        Assert.Null(await api.Accounts.FindAsync("cy", Cancel));
        Assert.False((await api.Accounts.FindAsync("ann", Cancel))!.IsAdmin);
        Assert.NotNull(await api.Get<IAccountAuthentication>().VerifyPasswordAsync("boss", WebApiUnderTest.Password, Cancel));
    }

    [Fact]
    public async Task AnAccountShowsItsDisplayNameAndItsRolesInTheDesignsOrderWithoutPlaylistsOrComment()
    {
        await using var api = await WebApiUnderTest.StartAsync(postgres);
        await api.AddAsync("boss", Everything);
        await api.AddAsync("noor", AccountRoles.CoverArt | AccountRoles.Download | AccountRoles.Stream | AccountRoles.Comment);
        var boss = api.OpenBrowser();
        await boss.SignInAsync("boss");

        Assert.Equal(HttpStatusCode.NoContent, (await boss.PutAsync("/api/accounts/boss", new { roles = new[] { "admin", "settings", "stream", "download", "upload", "coverArt", "comment" }, displayName = " Chris " })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await boss.PutAsync("/api/accounts/boss", new { roles = AdminRole, displayName = new string('n', 101) })).StatusCode);

        var listed = System.Text.Json.JsonDocument.Parse(await (await boss.GetAsync("/api/accounts")).Content.ReadAsStringAsync(Cancel)).RootElement;
        var byName = listed.EnumerateArray().ToDictionary(each => each.GetProperty("username").GetString()!);
        Assert.Equal("Chris", byName["boss"].GetProperty("displayName").GetString());
        Assert.Equal("Admin, Settings, Upload, Download, Covers, Play", byName["boss"].GetProperty("roleText").GetString());
        Assert.Equal("noor", byName["noor"].GetProperty("displayName").GetString());
        Assert.Equal("Download, Covers, Play", byName["noor"].GetProperty("roleText").GetString());

        Assert.Equal(HttpStatusCode.NoContent, (await boss.PutAsync("/api/accounts/boss", new { roles = AdminRole, displayName = " " })).StatusCode);
        Assert.Null((await api.Accounts.FindAsync("boss", Cancel))!.DisplayName);
    }

    [Fact]
    public async Task TheAccountListIsForAdministratorsAloneEvenWithTheSettingsRole()
    {
        await using var api = await WebApiUnderTest.StartAsync(postgres);
        await api.AddAsync("ann", AccountRoles.Settings | AccountRoles.Stream);
        var ann = api.OpenBrowser();
        await ann.SignInAsync("ann");

        Assert.Equal(HttpStatusCode.Forbidden, (await ann.GetAsync("/api/accounts")).StatusCode);
    }

    [Fact]
    public async Task SettingAnotherAccountsPasswordEndsItsSessionsButNotTheAdministrators()
    {
        await using var api = await WebApiUnderTest.StartAsync(postgres);
        await api.AddAsync("boss", Everything);
        await api.AddAsync("ann", Everything);
        var boss = api.OpenBrowser();
        var ann = api.OpenBrowser();
        await boss.SignInAsync("boss");
        await ann.SignInAsync("ann");
        var before = boss.Cookie;

        Assert.Equal(HttpStatusCode.NoContent, (await boss.PutAsync("/api/accounts/ann/password", new { password = "fresh" })).StatusCode);

        Assert.Equal(before, boss.Cookie);
        Assert.Equal(HttpStatusCode.OK, (await boss.GetAsync("/api/account")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await ann.GetAsync("/api/account")).StatusCode);
    }

    [Fact]
    public async Task ADeletedAccountsSessionEndsWithIt()
    {
        await using var api = await WebApiUnderTest.StartAsync(postgres);
        await api.AddAsync("boss", Everything);
        await api.AddAsync("ann", Everything);
        var boss = api.OpenBrowser();
        var ann = api.OpenBrowser();
        await boss.SignInAsync("boss");
        await ann.SignInAsync("ann");

        await boss.DeleteAsync("/api/accounts/ann");

        Assert.Equal(HttpStatusCode.Unauthorized, (await ann.GetAsync("/api/account")).StatusCode);
    }

    [Fact]
    public async Task AnAccountWithNeitherAdminNorSettingsCannotScanButAnAdministratorCan()
    {
        await using var api = await WebApiUnderTest.StartAsync(postgres);
        await api.AddAsync("boss", AccountRoles.Admin);
        await api.AddAsync("ann", AccountRoles.Download | AccountRoles.Stream);
        var ann = api.OpenBrowser();
        await ann.SignInAsync("ann");
        Assert.Equal(HttpStatusCode.Forbidden, (await ann.PostAsync("/api/library/scan")).StatusCode);

        var boss = api.OpenBrowser();
        await boss.SignInAsync("boss");
        var status = await Browser.ReadAsync(await boss.PostAsync("/api/library/scan"));

        Assert.True(status.GetProperty("isScanning").GetBoolean());
        Assert.Equal(100, status.GetProperty("songCount").GetInt32());
        Assert.Equal(1, api.Scan.Started);
    }
}
