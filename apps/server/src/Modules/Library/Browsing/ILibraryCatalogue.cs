namespace Fonoteca.Library.Browsing;

/// <summary>The library as artists, albums and songs.</summary>
public interface ILibraryCatalogue
{
    Task<IReadOnlyList<ArtistSummary>> GetArtistsAsync(MusicScope scope, CancellationToken cancellationToken);

    Task<ArtistDetails?> FindArtistAsync(string artistId, MusicScope scope, CancellationToken cancellationToken);

    Task<AlbumDetails?> FindAlbumAsync(string albumId, MusicScope scope, CancellationToken cancellationToken);

    Task<Song?> FindSongAsync(string songId, MusicScope scope, CancellationToken cancellationToken);

    Task<IReadOnlyList<GenreCount>> GetGenresAsync(MusicScope scope, CancellationToken cancellationToken);
}
