namespace Fonoteca.Insights;

/// <summary>Where the other services are. Each is asked at most once a <see cref="RequestGap"/>.</summary>
public sealed class InsightsOptions
{
    public string MusicBrainzUrl { get; set; } = "https://musicbrainz.org/";

    public string WikidataUrl { get; set; } = "https://www.wikidata.org/";

    public string WikipediaUrl { get; set; } = "https://en.wikipedia.org/";

    /// <summary>MusicBrainz allows one call a second.</summary>
    public TimeSpan RequestGap { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary>How long an answer is believed before the next ask for it fetches it again.</summary>
    public TimeSpan RefreshAfter { get; set; } = TimeSpan.FromDays(7);

    /// <summary>How long MusicBrainz's "no such thing" is believed. An answer that found something is kept for good.</summary>
    public TimeSpan NothingFoundRetryAfter { get; set; } = TimeSpan.FromDays(7);

    /// <summary>How long a request is answered with nothing, without asking, after the services failed to answer it.</summary>
    public TimeSpan RetryFailedAfter { get; set; } = TimeSpan.FromMinutes(1);
}
