using Fonoteca.Library.Browsing;

namespace Fonoteca.Library.Lists;

/// <summary>
/// The library picked from and paged through, within a <see cref="MusicScope"/>. The <c>Find</c> methods answer in the order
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
        MusicScope scope,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<Song>> FindSongsAsync(
        IReadOnlyList<string> ids,
        MusicScope scope,
        CancellationToken cancellationToken);

    /// <summary>The ids of the songs an artist is billed on, in no particular order.</summary>
    Task<IReadOnlyList<string>> GetSongIdsByArtistAsync(
        string artistId,
        MusicScope scope,
        CancellationToken cancellationToken);

    /// <summary>The ids of the songs billed to an artist of this name, as the library folds names.</summary>
    Task<IReadOnlyList<string>> GetSongIdsByArtistNameAsync(
        string artistName,
        MusicScope scope,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<FoundFolder>> FindFoldersAsync(
        IReadOnlyList<string> ids,
        MusicScope scope,
        CancellationToken cancellationToken);
}
