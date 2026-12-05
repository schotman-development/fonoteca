using Fonoteca.Library.Browsing;
using Fonoteca.Library.Insights;
using Fonoteca.Library.Lists;
using Fonoteca.Library.Retrieval;
using Fonoteca.Library.Scan;
using Fonoteca.Library.Search;
using Fonoteca.Library.Similarity;

namespace Fonoteca.Host;

/// <summary>A library with nothing in it, until the Library module can scan one.</summary>
internal sealed class StandInLibrary
    : ILibraryFolders, ILibraryCatalogue, ILibraryLists, ILibrarySearch, IMediaFiles, ILibraryScan,
        ILibraryInsights, ISonicSimilarity
{
    public Task<IReadOnlyList<SimilarSong>?> FindSimilarAsync(
        string songId,
        int count,
        MusicScope scope,
        CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<SimilarSong>?>(null);

    public Task<IReadOnlyList<SimilarSong>?> FindPathAsync(
        string startSongId,
        string endSongId,
        int count,
        MusicScope scope,
        CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<SimilarSong>?>(null);

    public Task<ArtistInsight?> FindArtistInsightAsync(
        string id,
        SimilarArtistQuery query,
        CancellationToken cancellationToken) =>
        Task.FromResult<ArtistInsight?>(null);

    public Task<AlbumInsight?> FindAlbumInsightAsync(
        string id,
        MusicScope scope,
        CancellationToken cancellationToken) =>
        Task.FromResult<AlbumInsight?>(null);

    public Task<IReadOnlyList<Song>?> FindSimilarSongsAsync(
        string id,
        int count,
        MusicScope scope,
        CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Song>?>(null);

    public Task<IReadOnlyList<Song>> GetTopSongsByArtistIdAsync(
        string artistId,
        int count,
        MusicScope scope,
        CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Song>>([]);

    public Task<IReadOnlyList<Song>> GetTopSongsAsync(
        string artistName,
        int count,
        MusicScope scope,
        CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Song>>([]);

    public Task<ScanState> GetStateAsync(MusicScope scope, CancellationToken cancellationToken) =>
        Task.FromResult(new ScanState(IsScanning: false, SongCount: 0));

    // There are no files to read, so a scan is over as soon as it is asked for.
    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task<SongFile?> FindSongFileAsync(string songId, MusicScope scope, CancellationToken cancellationToken) =>
        Task.FromResult<SongFile?>(null);

    public Task<CoverImage?> FindCoverAsync(
        string coverId,
        int? size,
        MusicScope scope,
        CancellationToken cancellationToken) =>
        Task.FromResult<CoverImage?>(null);

    public Task<SongLyrics?> FindLyricsAsync(
        string? artist,
        string? title,
        MusicScope scope,
        CancellationToken cancellationToken) =>
        Task.FromResult<SongLyrics?>(null);

    public Task<IReadOnlyList<LyricsTrack>?> FindSongLyricsAsync(
        string songId,
        MusicScope scope,
        CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<LyricsTrack>?>(null);

    public Task<IReadOnlyList<MusicRoot>> GetRootsAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<MusicRoot>>([]);

    public Task<DateTimeOffset> GetLastChangedAsync(CancellationToken cancellationToken) =>
        Task.FromResult(DateTimeOffset.UnixEpoch);

    public Task<FolderContents> GetRootContentsAsync(MusicScope scope, CancellationToken cancellationToken) =>
        Task.FromResult(new FolderContents([], []));

    public Task<FolderListing?> FindFolderAsync(string folderId, MusicScope scope, CancellationToken cancellationToken) =>
        Task.FromResult<FolderListing?>(null);

    public Task<IReadOnlyList<ArtistSummary>> GetArtistsAsync(MusicScope scope, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ArtistSummary>>([]);

    public Task<ArtistDetails?> FindArtistAsync(string artistId, MusicScope scope, CancellationToken cancellationToken) =>
        Task.FromResult<ArtistDetails?>(null);

    public Task<AlbumDetails?> FindAlbumAsync(string albumId, MusicScope scope, CancellationToken cancellationToken) =>
        Task.FromResult<AlbumDetails?>(null);

    public Task<Song?> FindSongAsync(string songId, MusicScope scope, CancellationToken cancellationToken) =>
        Task.FromResult<Song?>(null);

    public Task<IReadOnlyList<GenreCount>> GetGenresAsync(MusicScope scope, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<GenreCount>>([]);

    public Task<IReadOnlyList<AlbumSummary>> GetAlbumsAsync(AlbumQuery query, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<AlbumSummary>>([]);

    public Task<IReadOnlyList<Song>> GetRandomSongsAsync(RandomSongQuery query, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Song>>([]);

    public Task<IReadOnlyList<Song>> GetSongsByGenreAsync(GenreSongQuery query, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Song>>([]);

    public Task<IReadOnlyList<ArtistSummary>> FindArtistsAsync(
        IReadOnlyList<string> ids,
        MusicScope scope,
        CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ArtistSummary>>([]);

    public Task<IReadOnlyList<Song>> FindSongsAsync(
        IReadOnlyList<string> ids,
        MusicScope scope,
        CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Song>>([]);

    public Task<IReadOnlyList<FoundFolder>> FindFoldersAsync(
        IReadOnlyList<string> ids,
        MusicScope scope,
        CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<FoundFolder>>([]);

    public Task<IReadOnlyList<ArtistSummary>> SearchArtistsAsync(
        SearchQuery query,
        CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ArtistSummary>>([]);

    public Task<IReadOnlyList<Song>> SearchSongsAsync(SearchQuery query, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Song>>([]);

    public Task<IReadOnlyList<Folder>> SearchArtistFoldersAsync(
        SearchQuery query,
        CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Folder>>([]);
}
