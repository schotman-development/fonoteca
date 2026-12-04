using Fonoteca.Library.Browsing;

namespace Fonoteca.Library.Insights;

/// <summary>What the library knows about its music beyond what the files state.</summary>
public interface ILibraryInsights
{
    /// <summary>
    /// About the artist an id stands for: an artist, an artist folder, an album or a song. Null where
    /// the caller may see no such thing; empty where nothing is known about it.
    /// </summary>
    Task<ArtistInsight?> FindArtistInsightAsync(
        string id,
        SimilarArtistQuery query,
        CancellationToken cancellationToken);

    /// <summary>About an album, by its id or that of one of its songs.</summary>
    Task<AlbumInsight?> FindAlbumInsightAsync(string id, MusicScope scope, CancellationToken cancellationToken);

    /// <summary>
    /// Up to <paramref name="count"/> songs of the artist an id stands for and of similar artists, in
    /// random order. Null where the caller may see no such thing.
    /// </summary>
    Task<IReadOnlyList<Song>?> FindSimilarSongsAsync(
        string id,
        int count,
        MusicScope scope,
        CancellationToken cancellationToken);

    /// <summary>Up to <paramref name="count"/> of the artist's best known songs held, best known first.</summary>
    Task<IReadOnlyList<Song>> GetTopSongsAsync(
        string artistName,
        int count,
        MusicScope scope,
        CancellationToken cancellationToken);

    /// <summary>The same for an artist's id; empty where the caller may see no such artist.</summary>
    Task<IReadOnlyList<Song>> GetTopSongsByArtistIdAsync(
        string artistId,
        int count,
        MusicScope scope,
        CancellationToken cancellationToken);
}

/// <summary>
/// How many similar artists are wanted, and whether those the library does not hold count.
/// </summary>
public sealed record SimilarArtistQuery(int Count, bool IncludesNotPresent, MusicScope Scope);

/// <summary><see cref="CoverId"/> is a cover <c>IMediaFiles</c> serves.</summary>
public sealed record ArtistInsight
{
    public string? Biography { get; init; }
    public string? MusicBrainzId { get; init; }
    public string? ExternalUrl { get; init; }
    public string? CoverId { get; init; }
    public IReadOnlyList<SimilarArtist> SimilarArtists { get; init; } = [];
}

public sealed record AlbumInsight
{
    public string? Notes { get; init; }
    public string? MusicBrainzId { get; init; }
    public string? ExternalUrl { get; init; }
    public string? CoverId { get; init; }
}

/// <summary>
/// <see cref="Artist"/> is set where the library holds the artist, <see cref="Folder"/> where they
/// have a folder of their own.
/// </summary>
public sealed record SimilarArtist(string Name)
{
    public ArtistSummary? Artist { get; init; }
    public Folder? Folder { get; init; }
}
