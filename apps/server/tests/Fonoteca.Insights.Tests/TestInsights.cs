using Microsoft.Extensions.DependencyInjection;

namespace Fonoteca.Insights.Tests;

/// <summary>A clock a test moves on by hand.</summary>
internal sealed class TestClock : TimeProvider
{
    private static readonly DateTimeOffset Start = new(2026, 3, 4, 12, 0, 0, TimeSpan.Zero);

    public TimeSpan Elapsed { get; set; }

    public override DateTimeOffset GetUtcNow() => Start + Elapsed;
}

/// <summary>The module over a database of its own and services a test speaks for.</summary>
internal sealed class TestInsights : IAsyncDisposable
{
    public const string Artist = "b10bbbfc-cf9e-42e0-be17-e2c3e1d2600d";
    public const string Release = "f5bd57e4-9fb0-42a4-bc4d-d0ab1c6e9d0f";
    public const string Group = "1b022e01-4da6-387b-8658-8678046e4cef";
    public const string Neighbour = "83d91898-7763-47d7-b03b-b92132375c47";

    private ServiceProvider? _services;

    public TestClock Clock { get; } = new();

    public FakeServices Services { get; } = new();

    public IOutsideFacts Facts => _services!.GetRequiredService<IOutsideFacts>();

    public IOutsideFactsRefresh Refresh => _services!.GetRequiredService<IOutsideFactsRefresh>();

    /// <summary>The services as they are when everything is known of <see cref="Artist"/>.</summary>
    public FakeServices WithTheBeatles() => Services
        .Says("https://musicbrainz.test/ws/2/artist/", """{"annotation":"A band.","relations":[{"type":"wikidata","url":{"resource":"https://www.wikidata.org/wiki/Q1299"}}]}""")
        .Says("https://wikidata.test/wiki/Special:EntityData/Q1299.json", """{"entities":{"Q1299":{"sitelinks":{"enwiki":{"title":"The Beatles"}}}}}""")
        .Says("https://wikipedia.test/api/rest_v1/page/summary/The_Beatles", """{"type":"standard","extract":"The Beatles were an English rock band.","content_urls":{"desktop":{"page":"https://wikipedia.test/wiki/The_Beatles"}}}""")
        .Says("https://labs.test/similar-artists/json?artist_mbids=" + Artist, $$"""[{"artist_mbid":"{{Neighbour}}","name":"Pink Floyd","score":10},{"artist_mbid":"{{Artist}}","name":"Themselves","score":99},{"artist_mbid":"not-an-id","name":"Bad","score":5}]""");

    public static async Task<TestInsights> CreateAsync(Postgres postgres, Action<InsightsOptions>? configure = null)
    {
        var insights = new TestInsights();
        var options = new InsightsOptions
        {
            MusicBrainzUrl = "https://musicbrainz.test/",
            ListenBrainzLabsUrl = "https://labs.test/",
            WikidataUrl = "https://wikidata.test/",
            WikipediaUrl = "https://wikipedia.test/",
            RequestGap = TimeSpan.Zero,
        };
        configure?.Invoke(options);
        insights._services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<TimeProvider>(insights.Clock)
            .AddSingleton(insights.Services.Client())
            .AddInsights(options, postgres.NewDatabase())
            .BuildServiceProvider();
        await insights._services.MigrateInsightsAsync();
        return insights;
    }

    public async ValueTask DisposeAsync()
    {
        if (_services is not null)
        {
            await _services.DisposeAsync();
        }
    }
}
