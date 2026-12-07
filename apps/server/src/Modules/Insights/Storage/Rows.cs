using Fonoteca.Insights;

namespace Fonoteca.Insights.Storage;

internal sealed class ArtistFactsRow
{
    /// <summary>The MusicBrainz artist id as lower-case text.</summary>
    public required string ArtistId { get; init; }

    public string? Biography { get; set; }
    public string? Url { get; set; }
    public required List<SimilarArtistFact> Similar { get; set; }

    /// <summary>When the services were asked; an answer of nothing counts.</summary>
    public required DateTimeOffset AskedAt { get; set; }
}

internal sealed class AlbumFactsRow
{
    /// <summary>The MusicBrainz release id as lower-case text.</summary>
    public required string AlbumId { get; init; }

    public string? Notes { get; set; }
    public string? Url { get; set; }
    public required DateTimeOffset AskedAt { get; set; }
}
