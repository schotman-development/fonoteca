using System.Net;

namespace Fonoteca.Insights.Tests;

public sealed class InsightsTests(Postgres postgres)
{
    [Fact]
    public async Task AnArtistIsAskedAboutOnceAndThenKept()
    {
        await using var insights = await TestInsights.CreateAsync(postgres);
        insights.WithTheBeatles();

        var first = await insights.Facts.FindArtistAsync(TestInsights.Artist, TestContext.Current.CancellationToken);
        var asked = insights.Services.Asked.Count;
        var second = await insights.Facts.FindArtistAsync(TestInsights.Artist, TestContext.Current.CancellationToken);

        Assert.Equal("The Beatles were an English rock band.", first!.Biography);
        Assert.Equal("https://wikipedia.test/wiki/The_Beatles", first.Url);
        Assert.Equal(first.Biography, second!.Biography);
        Assert.Equal(3, asked);
        Assert.Equal(asked, insights.Services.Asked.Count);
    }

    [Fact]
    public async Task WithNoArticleTheMusicBrainzNoteStandsIn()
    {
        await using var insights = await TestInsights.CreateAsync(postgres);
        insights.Services.Says("https://musicbrainz.test/ws/2/artist/", """{"annotation":"  A band.  ","relations":[]}""");

        var facts = await insights.Facts.FindArtistAsync(TestInsights.Artist, TestContext.Current.CancellationToken);

        Assert.Equal("A band.", facts!.Biography);
        Assert.Null(facts.Url);
    }

    [Fact]
    public async Task AMusicBrainzNoteIsShownWithoutItsWikiMarkup()
    {
        await using var insights = await TestInsights.CreateAsync(postgres);
        insights.Services.Says(
            "https://musicbrainz.test/ws/2/artist/",
            "{\"annotation\":\"== Early ==\\n'''Bold''' and ''soft'' see [https://example.test/a|the site] and [https://example.test/b]\\n* one\",\"relations\":[]}");

        var facts = await insights.Facts.FindArtistAsync(TestInsights.Artist, TestContext.Current.CancellationToken);

        Assert.Equal("Early\nBold and soft see the site and https://example.test/b\n- one", facts!.Biography);
    }

    [Fact]
    public async Task ADisambiguationPageIsNoArticle()
    {
        await using var insights = await TestInsights.CreateAsync(postgres);
        insights.WithTheBeatles()
            .Says("https://wikipedia.test/api/rest_v1/page/summary/", """{"type":"disambiguation","extract":"may refer to","content_urls":{"desktop":{"page":"https://wikipedia.test/wiki/x"}}}""");

        var facts = await insights.Facts.FindArtistAsync(TestInsights.Artist, TestContext.Current.CancellationToken);

        Assert.Equal("A band.", facts!.Biography);
    }

    [Fact]
    public async Task AnArticlePageOutsideWikipediaIsNotBelieved()
    {
        await using var insights = await TestInsights.CreateAsync(postgres);
        insights.WithTheBeatles()
            .Says("https://wikipedia.test/api/rest_v1/page/summary/", """{"type":"standard","extract":"x","content_urls":{"desktop":{"page":"https://evil.example/wiki/x"}}}""");

        var facts = await insights.Facts.FindArtistAsync(TestInsights.Artist, TestContext.Current.CancellationToken);

        Assert.Null(facts!.Url);
    }

    [Theory]
    [InlineData("https://musicbrainz.test/ws/2/artist/")]
    [InlineData("https://wikidata.test/wiki/")]
    public async Task AServiceThatCannotAnswerLeavesNothingBehind(string failing)
    {
        await using var insights = await TestInsights.CreateAsync(postgres);
        insights.WithTheBeatles().Says(failing, "busy", HttpStatusCode.ServiceUnavailable);

        Assert.Null(await insights.Facts.FindArtistAsync(TestInsights.Artist, TestContext.Current.CancellationToken));

        insights.Clock.Elapsed = TimeSpan.FromMinutes(2);
        insights.WithTheBeatles();
        Assert.NotNull(await insights.Facts.FindArtistAsync(TestInsights.Artist, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task AnAnswerThatCannotBeReadLeavesNothingBehind()
    {
        await using var insights = await TestInsights.CreateAsync(postgres);
        insights.WithTheBeatles().Says("https://wikipedia.test/", "<html>");

        Assert.Null(await insights.Facts.FindArtistAsync(TestInsights.Artist, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task AnArtistTheServicesDoNotKnowIsKnownToHaveNoFacts()
    {
        await using var insights = await TestInsights.CreateAsync(postgres);

        var facts = await insights.Facts.FindArtistAsync(TestInsights.Artist, TestContext.Current.CancellationToken);
        var asked = insights.Services.Asked.Count;
        await insights.Facts.FindArtistAsync(TestInsights.Artist, TestContext.Current.CancellationToken);

        Assert.Null(facts!.Biography);
        Assert.Null(facts.Url);
        Assert.Equal(asked, insights.Services.Asked.Count);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-an-id")]
    [InlineData("../../etc/passwd")]
    public async Task TextThatIsNoIdIsNeverAsked(string text)
    {
        await using var insights = await TestInsights.CreateAsync(postgres);

        Assert.Null(await insights.Facts.FindArtistAsync(text, TestContext.Current.CancellationToken));
        Assert.Null(await insights.Facts.FindAlbumAsync(text, TestContext.Current.CancellationToken));
        Assert.Empty(insights.Services.Asked);
    }

    [Fact]
    public async Task AnOldAnswerIsGivenAsItIsAndAskedAgainInTheBackground()
    {
        await using var insights = await TestInsights.CreateAsync(postgres);
        insights.WithTheBeatles();
        await insights.Facts.FindArtistAsync(TestInsights.Artist, TestContext.Current.CancellationToken);
        insights.Services.Says("https://wikipedia.test/api/rest_v1/page/summary/", """{"type":"standard","extract":"Newer.","content_urls":{"desktop":{"page":"https://wikipedia.test/wiki/The_Beatles"}}}""");
        insights.Clock.Elapsed = TimeSpan.FromDays(8);
        var asked = insights.Services.Asked.Count;

        var stale = await insights.Facts.FindArtistAsync(TestInsights.Artist, TestContext.Current.CancellationToken);
        Assert.Equal(asked, insights.Services.Asked.Count);
        Assert.Equal("The Beatles were an English rock band.", stale!.Biography);

        using var stop = new CancellationTokenSource();
        var running = insights.Refresh.RunAsync(stop.Token);
        var fresh = stale;
        for (var tries = 0; tries < 200 && fresh == stale; tries++)
        {
            await Task.Delay(50, TestContext.Current.CancellationToken);
            fresh = await insights.Facts.FindArtistAsync(TestInsights.Artist, TestContext.Current.CancellationToken);
        }

        await stop.CancelAsync();
        await running;
        Assert.Equal("Newer.", fresh!.Biography);
    }

    [Fact]
    public async Task AnAlbumTakesItsArticleFromItsReleaseGroup()
    {
        await using var insights = await TestInsights.CreateAsync(postgres);
        insights.Services
            .Says("https://musicbrainz.test/ws/2/release/", $$$"""{"annotation":"Release note.","release-group":{"id":"{{{TestInsights.Group}}}"}}""")
            .Says("https://musicbrainz.test/ws/2/release-group/", """{"annotation":"Group note.","relations":[{"type":"wikidata","url":{"resource":"https://www.wikidata.org/wiki/Q1299"}}]}""")
            .Says("https://wikidata.test/", """{"entities":{"Q1299":{"sitelinks":{"enwiki":{"title":"Revolver (Beatles album)"}}}}}""")
            .Says("https://wikipedia.test/api/rest_v1/page/summary/Revolver_%28Beatles_album%29", """{"type":"standard","extract":"Seventh.","content_urls":{"desktop":{"page":"https://wikipedia.test/wiki/Revolver"}}}""");

        var facts = await insights.Facts.FindAlbumAsync(TestInsights.Release, TestContext.Current.CancellationToken);

        Assert.Equal(new AlbumFacts("Seventh.", "https://wikipedia.test/wiki/Revolver"), facts);
    }

    [Fact]
    public async Task AnAlbumWithNoArticleHasTheNoteOfItsGroupThenItsRelease()
    {
        await using var insights = await TestInsights.CreateAsync(postgres);
        insights.Services
            .Says("https://musicbrainz.test/ws/2/release/", $$$"""{"annotation":"Release note.","release-group":{"id":"{{{TestInsights.Group}}}"}}""")
            .Says("https://musicbrainz.test/ws/2/release-group/", """{"annotation":"","relations":[]}""");

        var facts = await insights.Facts.FindAlbumAsync(TestInsights.Release, TestContext.Current.CancellationToken);

        Assert.Equal("Release note.", facts!.Notes);
    }

    [Fact]
    public async Task EveryCallNamesItselfAndIsSpacedPerService()
    {
        await using var insights = await TestInsights.CreateAsync(postgres, options => options.RequestGap = TimeSpan.FromMilliseconds(300));
        insights.Services
            .Says("https://musicbrainz.test/ws/2/release/", $$$"""{"release-group":{"id":"{{{TestInsights.Group}}}"}}""")
            .Says("https://musicbrainz.test/ws/2/release-group/", """{"relations":[]}""");
        var started = System.Diagnostics.Stopwatch.StartNew();

        await insights.Facts.FindAlbumAsync(TestInsights.Release, TestContext.Current.CancellationToken);

        Assert.True(started.Elapsed >= TimeSpan.FromMilliseconds(250), started.Elapsed.ToString());
        Assert.All(insights.Services.Agents, agent => Assert.Equal("Fonoteca/1", agent));
        Assert.Equal(2, insights.Services.Asked.Count);
    }

    [Fact]
    public async Task AFailedAskIsNotRepeatedByEveryRequestUntilAMinuteHasPassed()
    {
        await using var insights = await TestInsights.CreateAsync(postgres);
        insights.Services.Says("https://musicbrainz.test/ws/2/artist/", "busy", HttpStatusCode.ServiceUnavailable);

        Assert.Null(await insights.Facts.FindArtistAsync(TestInsights.Artist, TestContext.Current.CancellationToken));
        var asked = insights.Services.Asked.Count;
        Assert.Null(await insights.Facts.FindArtistAsync(TestInsights.Artist, TestContext.Current.CancellationToken));
        Assert.Equal(asked, insights.Services.Asked.Count);

        insights.Clock.Elapsed = TimeSpan.FromMinutes(2);
        insights.WithTheBeatles();
        Assert.NotNull(await insights.Facts.FindArtistAsync(TestInsights.Artist, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ACallerGivingUpDoesNotEndTheAskTheOthersWaitOn()
    {
        await using var insights = await TestInsights.CreateAsync(postgres);
        insights.WithTheBeatles();
        using var impatient = new CancellationTokenSource();
        await impatient.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => insights.Facts.FindArtistAsync(TestInsights.Artist, impatient.Token));
        var patient = await insights.Facts.FindArtistAsync(TestInsights.Artist, TestContext.Current.CancellationToken);

        Assert.NotNull(patient);
    }

    [Fact]
    public async Task AnOldAnswerIsQueuedOnceHoweverOftenItIsAskedFor()
    {
        await using var insights = await TestInsights.CreateAsync(postgres);
        insights.WithTheBeatles();
        await insights.Facts.FindArtistAsync(TestInsights.Artist, TestContext.Current.CancellationToken);
        insights.Clock.Elapsed = TimeSpan.FromDays(8);
        var asked = insights.Services.Asked.Count;
        for (var request = 0; request < 3; request++)
        {
            await insights.Facts.FindArtistAsync(TestInsights.Artist, TestContext.Current.CancellationToken);
        }

        using var stop = new CancellationTokenSource();
        var running = insights.Refresh.RunAsync(stop.Token);
        for (var tries = 0; tries < 200 && insights.Services.Asked.Count < asked + 3; tries++)
        {
            await Task.Delay(50, TestContext.Current.CancellationToken);
        }

        await Task.Delay(300, TestContext.Current.CancellationToken);
        await stop.CancelAsync();
        await running;
        Assert.Equal(asked + 3, insights.Services.Asked.Count);
    }
}
