namespace Fonoteca.Insights.Storage;

internal sealed class ArtistFactsRow
{
    /// <summary>The MusicBrainz artist id as lower-case text.</summary>
    public required string ArtistId { get; init; }

    public string? Biography { get; set; }
    public string? Url { get; set; }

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

internal enum MusicBrainzKind
{
    Artist,
    Release,
    Work,
}

/// <summary>
/// One answer of MusicBrainz's, whole, as the Sdk's record in JSON. A row with no document is the
/// answer "no such thing": the ask is stamped all the same.
/// </summary>
internal sealed class MusicBrainzAnswerRow
{
    public required MusicBrainzKind Kind { get; init; }

    /// <summary>The MusicBrainz id as lower-case text.</summary>
    public required string Id { get; init; }

    public string? Document { get; set; }

    public required DateTimeOffset AskedAt { get; set; }
}
