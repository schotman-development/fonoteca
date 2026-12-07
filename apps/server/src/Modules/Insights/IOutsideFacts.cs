namespace Fonoteca.Insights;

/// <summary>
/// What other services know about music, kept here so a request waits on them once. Both ask by
/// MusicBrainz id; text that is no id is answered with nothing.
/// </summary>
public interface IOutsideFacts
{
    /// <summary>
    /// What is known of an artist, by MusicBrainz artist id. Null where it could not be asked and has
    /// not been before; a week-old answer is given as it stands and asked again in the background.
    /// </summary>
    Task<ArtistFacts?> FindArtistAsync(string musicBrainzId, CancellationToken cancellationToken);

    /// <summary>The same for an album, by MusicBrainz release id.</summary>
    Task<AlbumFacts?> FindAlbumAsync(string releaseMusicBrainzId, CancellationToken cancellationToken);
}

/// <summary>
/// <see cref="Biography"/> is Wikipedia's introduction, else MusicBrainz's own note as its wiki stored
/// it. <see cref="Url"/> is the Wikipedia page. <see cref="Similar"/> is the closest first.
/// </summary>
public sealed record ArtistFacts(string? Biography, string? Url, IReadOnlyList<SimilarArtistFact> Similar);

public sealed record SimilarArtistFact(string MusicBrainzId, string Name);

/// <summary>Where <see cref="Notes"/> and <see cref="Url"/> come from as they do for an artist.</summary>
public sealed record AlbumFacts(string? Notes, string? Url);

/// <summary>Runs the background asking again of what has grown old, until it is cancelled.</summary>
public interface IOutsideFactsRefresh
{
    Task RunAsync(CancellationToken cancellationToken);
}
