using Fonoteca.Sdk;

namespace Fonoteca.Insights.Tests;

public sealed class PluginSourceTests(Postgres postgres)
{
    private sealed class Source(Func<FactAnswer?> answer) : IFactSource
    {
        public int Asked { get; private set; }

        public Task<FactAnswer?> AskAboutArtistAsync(Guid musicBrainzArtistId, CancellationToken cancellationToken)
        {
            Asked++;
            return Task.FromResult(answer());
        }

        public Task<FactAnswer?> AskAboutAlbumAsync(Guid musicBrainzReleaseId, CancellationToken cancellationToken)
        {
            Asked++;
            return Task.FromResult(answer());
        }
    }

    private static Source Says(string text, string? url = null) => new(() => new FactAnswer(text, url));

    private static Source Fails() => new(() => throw new FactSourceUnavailableException("down"));

    private static Source Silent() => new(() => null);

    private async Task<TestInsights> InsightsWithNothingAtMusicBrainzAsync(params IFactSource[] plugins)
    {
        var insights = await TestInsights.CreateAsync(postgres, null, plugins);
        insights.Services.Says("https://musicbrainz.test/ws/2/artist/", """{"relations":[]}""");
        return insights;
    }

    [Fact]
    public async Task APluginAnswersWhereMusicBrainzAndWikipediaHaveNothing()
    {
        var plugin = Says("From a plugin.", "https://example.test/artist");
        await using var insights = await InsightsWithNothingAtMusicBrainzAsync(plugin);

        var facts = await insights.Facts.FindArtistAsync(TestInsights.Artist, TestContext.Current.CancellationToken);

        Assert.Equal("From a plugin.", facts!.Biography);
        Assert.Equal("https://example.test/artist", facts.Url);
    }

    [Fact]
    public async Task APluginIsNotAskedWhereTheOwnSourcesHaveText()
    {
        var plugin = Says("From a plugin.");
        await using var insights = await TestInsights.CreateAsync(postgres, null, plugin);
        insights.WithTheBeatles();

        var facts = await insights.Facts.FindArtistAsync(TestInsights.Artist, TestContext.Current.CancellationToken);

        Assert.Equal("The Beatles were an English rock band.", facts!.Biography);
        Assert.Equal(0, plugin.Asked);
    }

    [Fact]
    public async Task TheFirstPluginWithTextWinsAndOneThatFailsIsSkipped()
    {
        var first = Fails();
        var second = Silent();
        var third = Says("Third.");
        var fourth = Says("Fourth.");
        await using var insights = await InsightsWithNothingAtMusicBrainzAsync(first, second, third, fourth);

        var facts = await insights.Facts.FindArtistAsync(TestInsights.Artist, TestContext.Current.CancellationToken);

        Assert.Equal("Third.", facts!.Biography);
        Assert.Equal([1, 1, 1, 0], [first.Asked, second.Asked, third.Asked, fourth.Asked]);
    }

    [Fact]
    public async Task WhereNoPluginHasTextAndOneCouldNotBeAskedNothingIsKept()
    {
        var down = Fails();
        await using var insights = await InsightsWithNothingAtMusicBrainzAsync(down, Silent());

        Assert.Null(await insights.Facts.FindArtistAsync(TestInsights.Artist, TestContext.Current.CancellationToken));
        Assert.Null(await insights.Facts.FindArtistAsync(TestInsights.Artist, TestContext.Current.CancellationToken));

        // Not stored as an answer: the second ask went to the sources again, after the time a failed ask is left alone.
        Assert.Equal(1, down.Asked);
        insights.Clock.Elapsed = TimeSpan.FromMinutes(2);
        Assert.Null(await insights.Facts.FindArtistAsync(TestInsights.Artist, TestContext.Current.CancellationToken));
        Assert.Equal(2, down.Asked);
    }

    [Fact]
    public async Task APluginAlbumAnswerIsUsedToo()
    {
        await using var insights = await TestInsights.CreateAsync(postgres, null, Says("Notes from a plugin."));
        insights.Services.Says("https://musicbrainz.test/ws/2/release/", """{"relations":[]}""");

        var facts = await insights.Facts.FindAlbumAsync(TestInsights.Release, TestContext.Current.CancellationToken);

        Assert.Equal("Notes from a plugin.", facts!.Notes);
    }

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("not a link")]
    public async Task ALinkThatIsNotAWebAddressIsDropped(string url)
    {
        await using var insights = await InsightsWithNothingAtMusicBrainzAsync(Says("Text.", url));

        var facts = await insights.Facts.FindArtistAsync(TestInsights.Artist, TestContext.Current.CancellationToken);

        Assert.Equal("Text.", facts!.Biography);
        Assert.Null(facts.Url);
    }
}
