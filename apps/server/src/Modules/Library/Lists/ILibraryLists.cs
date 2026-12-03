using Fonoteca.Library.Browsing;

namespace Fonoteca.Library.Lists;

/// <summary>
/// The library picked from and paged through. A root id, where given, is one
/// <see cref="ILibraryFolders.GetRootsAsync"/> names. The <c>Find</c> methods answer in the order
/// the ids are given and skip any id that is not of the kind asked for.
/// </summary>
public interface ILibraryLists
{
    Task<IReadOnlyList<AlbumSummary>> GetAlbumsAsync(AlbumQuery query, CancellationToken cancellationToken);

    Task<IReadOnlyList<Song>> GetRandomSongsAsync(
        RandomSongQuery query,
        CancellationToken cancellationToken);

    /// <summary>The songs of one genre, in a stable order.</summary>
    Task<IReadOnlyList<Song>> GetSongsByGenreAsync(
        GenreSongQuery query,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<ArtistSummary>> FindArtistsAsync(
        IReadOnlyList<string> ids,
        int? rootId,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<Song>> FindSongsAsync(
        IReadOnlyList<string> ids,
        int? rootId,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<FoundFolder>> FindFoldersAsync(
        IReadOnlyList<string> ids,
        int? rootId,
        CancellationToken cancellationToken);
}
