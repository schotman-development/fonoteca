namespace Fonoteca.Library.Browsing;

/// <summary>The library as artists, albums and songs.</summary>
public interface ILibraryCatalogue
{
    /// <summary>
    /// The artists of one root, or of all of them where <paramref name="rootId"/> is null. A given
    /// id is one <see cref="ILibraryFolders.GetRootsAsync"/> names.
    /// </summary>
    Task<IReadOnlyList<ArtistSummary>> GetArtistsAsync(int? rootId, CancellationToken cancellationToken);

    Task<ArtistDetails?> FindArtistAsync(string artistId, CancellationToken cancellationToken);

    Task<AlbumDetails?> FindAlbumAsync(string albumId, CancellationToken cancellationToken);

    Task<Song?> FindSongAsync(string songId, CancellationToken cancellationToken);

    Task<IReadOnlyList<GenreCount>> GetGenresAsync(CancellationToken cancellationToken);
}
