using Fonoteca.Library.Browsing;
using Fonoteca.Library.Lists;

namespace Fonoteca.Host;

/// <summary>A library with nothing in it, until the Library module can scan one.</summary>
internal sealed class StandInLibrary : ILibraryFolders, ILibraryCatalogue, ILibraryLists
{
    public Task<IReadOnlyList<MusicRoot>> GetRootsAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<MusicRoot>>([]);

    public Task<DateTimeOffset> GetLastChangedAsync(CancellationToken cancellationToken) =>
        Task.FromResult(DateTimeOffset.UnixEpoch);

    public Task<FolderContents> GetRootContentsAsync(int? rootId, CancellationToken cancellationToken) =>
        Task.FromResult(new FolderContents([], []));

    public Task<FolderListing?> FindFolderAsync(string folderId, CancellationToken cancellationToken) =>
        Task.FromResult<FolderListing?>(null);

    public Task<IReadOnlyList<ArtistSummary>> GetArtistsAsync(int? rootId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ArtistSummary>>([]);

    public Task<ArtistDetails?> FindArtistAsync(string artistId, CancellationToken cancellationToken) =>
        Task.FromResult<ArtistDetails?>(null);

    public Task<AlbumDetails?> FindAlbumAsync(string albumId, CancellationToken cancellationToken) =>
        Task.FromResult<AlbumDetails?>(null);

    public Task<Song?> FindSongAsync(string songId, CancellationToken cancellationToken) =>
        Task.FromResult<Song?>(null);

    public Task<IReadOnlyList<GenreCount>> GetGenresAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<GenreCount>>([]);

    public Task<IReadOnlyList<AlbumSummary>> GetAlbumsAsync(AlbumQuery query, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<AlbumSummary>>([]);

    public Task<IReadOnlyList<Song>> GetRandomSongsAsync(RandomSongQuery query, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Song>>([]);

    public Task<IReadOnlyList<Song>> GetSongsByGenreAsync(GenreSongQuery query, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Song>>([]);

    public Task<IReadOnlyList<ArtistSummary>> FindArtistsAsync(
        IReadOnlyList<string> ids,
        int? rootId,
        CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ArtistSummary>>([]);

    public Task<IReadOnlyList<Song>> FindSongsAsync(
        IReadOnlyList<string> ids,
        int? rootId,
        CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Song>>([]);

    public Task<IReadOnlyList<FoundFolder>> FindFoldersAsync(
        IReadOnlyList<string> ids,
        int? rootId,
        CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<FoundFolder>>([]);
}
