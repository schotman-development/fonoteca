using System.Net;
using System.Text.Json;
using Fonoteca.Kernel.Events;
using Fonoteca.Kernel.Jobs;
using Fonoteca.Listening.Accounts;

namespace Fonoteca.WebApi.Tests;

public sealed class ActivityEndpointTests(Postgres postgres)
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private async Task<(WebApiUnderTest Api, Browser Browser)> SignedInAsync(AccountRoles roles)
    {
        var api = await WebApiUnderTest.StartAsync(postgres);
        await api.AddAsync("ann", roles);
        var browser = api.OpenBrowser();
        await browser.SignInAsync("ann");
        return (api, browser);
    }

    [Theory]
    [InlineData("GET", "/api/activity")]
    [InlineData("POST", "/api/activity/e1/undo")]
    [InlineData("GET", "/api/passes/flow")]
    [InlineData("POST", "/api/passes/flow")]
    public async Task AVisitorWithNoSessionIsRefused(string method, string path)
    {
        await using var api = await WebApiUnderTest.StartAsync(postgres);
        var visitor = api.OpenBrowser();

        var response = method == "GET" ? await visitor.GetAsync(path) : await visitor.PostAsync(path);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task TheLogIsListedByDayWithItsFollowUpAndPassesTheFiltersOn()
    {
        var (api, ann) = await SignedInAsync(AccountRoles.None);
        await using var _ = api;

        var page = await Browser.ReadAsync(await ann.GetAsync("/api/activity?days=2&utcOffsetMinutes=120&album=al-1"));

        var asked = api.Get<FakeActivity>().Asked!;
        Assert.Equal((2, 120, new EventScope(EventScopeKind.Album, "al-1")), (asked.Days, asked.UtcOffsetMinutes, asked.Scope));
        var day = page.GetProperty("days")[0];
        Assert.Equal("2026-12-10", day.GetProperty("date").GetString());
        var first = day.GetProperty("events")[0];
        Assert.Equal("Filed it", first.GetProperty("sentence").GetString());
        Assert.Equal("Undo", first.GetProperty("followUp").GetProperty("kind").GetString());
        Assert.NotEqual(JsonValueKind.Null, page.GetProperty("next").ValueKind);
    }

    [Theory]
    [InlineData("days=0")]
    [InlineData("days=15")]
    [InlineData("utcOffsetMinutes=900")]
    [InlineData("album=a&folder=f")]
    public async Task ARequestThatCannotBeAnsweredIsRefusedBeforeTheLogIsRead(string query)
    {
        var (api, ann) = await SignedInAsync(AccountRoles.None);
        await using var _ = api;

        var response = await ann.GetAsync("/api/activity?" + query);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Null(api.Get<FakeActivity>().Asked);
    }

    [Fact]
    public async Task OnlyAnAdministratorStepsAChangeBack()
    {
        var (api, ann) = await SignedInAsync(AccountRoles.Stream);
        await using var _ = api;

        Assert.Equal(HttpStatusCode.Forbidden, (await ann.PostAsync("/api/activity/e1/undo")).StatusCode);
        Assert.Null(api.Get<FakeActivity>().Undone);
    }

    [Theory]
    [InlineData(ActivityUndoResult.Undone, HttpStatusCode.NoContent)]
    [InlineData(ActivityUndoResult.AlreadyUndone, HttpStatusCode.NoContent)]
    [InlineData(ActivityUndoResult.NotFound, HttpStatusCode.NotFound)]
    [InlineData(ActivityUndoResult.NotUndoable, HttpStatusCode.Conflict)]
    [InlineData(ActivityUndoResult.Refused, HttpStatusCode.Conflict)]
    public async Task AnUndoIsAnsweredByWhatHappenedToTheChange(ActivityUndoResult result, HttpStatusCode expected)
    {
        var (api, ann) = await SignedInAsync(AccountRoles.Admin);
        await using var _ = api;
        api.Get<FakeActivity>().UndoResult = result;

        var response = await ann.PostAsync("/api/activity/e1/undo");

        Assert.Equal(expected, response.StatusCode);
        Assert.Equal("e1", api.Get<FakeActivity>().Undone);
    }

    [Fact]
    public async Task TheFlowViewSaysWhenTheLastFullRunFinishedAndWhetherWritesAreOff()
    {
        var (api, ann) = await SignedInAsync(AccountRoles.None);
        await using var _ = api;

        var view = await Browser.ReadAsync(await ann.GetAsync("/api/passes/flow"));

        Assert.Equal(7, view.GetProperty("status").GetProperty("steps").GetArrayLength());
        Assert.Equal("2026-12-09T03:42:00+00:00", view.GetProperty("lastFullRunFinishedUtc").GetString());
        Assert.False(view.GetProperty("fileWritesAllowed").GetBoolean());
        Assert.True(view.GetProperty("runsAfterScan").GetBoolean());
    }

    [Fact]
    public async Task OnlyAnAdministratorStartsTheFlow()
    {
        var (api, ann) = await SignedInAsync(AccountRoles.Settings);
        await using var _ = api;

        Assert.Equal(HttpStatusCode.Forbidden, (await ann.PostAsync("/api/passes/flow")).StatusCode);
        Assert.False(api.Get<FakeFlow>().WasStarted);
    }

    [Fact]
    public async Task AnEmptyBodyStartsTheWholeFlowAndANamedStepOnlyThatStep()
    {
        var (api, ann) = await SignedInAsync(AccountRoles.Admin);
        await using var _ = api;
        var flow = api.Get<FakeFlow>();

        var whole = await ann.PostAsync("/api/passes/flow");
        var wholeStep = flow.StartedStep;
        var one = await ann.PostAsync("/api/passes/flow", new { pass = "Probe" });

        Assert.Equal(HttpStatusCode.Accepted, whole.StatusCode);
        Assert.Null(wholeStep);
        Assert.Equal(HttpStatusCode.Accepted, one.StatusCode);
        Assert.Equal("Probe", flow.StartedStep);
    }

    [Theory]
    [InlineData(FlowStart.AlreadyRunning, HttpStatusCode.Conflict)]
    [InlineData(FlowStart.NotAvailable, HttpStatusCode.Conflict)]
    [InlineData(FlowStart.UnknownStep, HttpStatusCode.BadRequest)]
    public async Task AStartTheFlowRefusesIsAnsweredWithWhy(FlowStart answer, HttpStatusCode expected)
    {
        var (api, ann) = await SignedInAsync(AccountRoles.Admin);
        await using var _ = api;
        api.Get<FakeFlow>().Answer = answer;

        Assert.Equal(expected, (await ann.PostAsync("/api/passes/flow", new { pass = "Scan" })).StatusCode);
    }
}
