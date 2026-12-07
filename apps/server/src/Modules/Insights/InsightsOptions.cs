namespace Fonoteca.Insights;

/// <summary>Where the other services are. Each is asked at most once a <see cref="RequestGap"/>.</summary>
public sealed class InsightsOptions
{
    public string MusicBrainzUrl { get; set; } = "https://musicbrainz.org/";

    /// <summary>ListenBrainz's labs, which serves similar artists without a token.</summary>
    public string ListenBrainzLabsUrl { get; set; } = "https://labs.api.listenbrainz.org/";

    public string WikidataUrl { get; set; } = "https://www.wikidata.org/";

    public string WikipediaUrl { get; set; } = "https://en.wikipedia.org/";

    /// <summary>
    /// The name of the way ListenBrainz works out similar artists. Its documentation lists none, so
    /// this is the one its own pages use.
    /// </summary>
    public string SimilarArtistsAlgorithm { get; set; } =
        "session_based_days_9000_session_300_contribution_5_threshold_15_limit_50_skip_30";

    /// <summary>MusicBrainz and ListenBrainz allow one call a second.</summary>
    public TimeSpan RequestGap { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary>How long an answer is believed before the next ask for it fetches it again.</summary>
    public TimeSpan RefreshAfter { get; set; } = TimeSpan.FromDays(7);
}
