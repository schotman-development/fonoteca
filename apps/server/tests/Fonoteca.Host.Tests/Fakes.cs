using Fonoteca.Insights;
using Fonoteca.Library.Browsing;
using Fonoteca.Library.Lists;
using Fonoteca.Library.Similarity;
using Fonoteca.Similarity;

namespace Fonoteca.Host.Tests;

internal static class Songs
{
    public static Song Of(string id, string artistId) =>
        new()
        {
            Id = id,
            Title = id,
            Added = DateTimeOffset.UnixEpoch,
            Path = id + ".flac",
            Size = 1,
            Suffix = "flac",
            ContentType = "audio/flac",
            ArtistId = artistId,
        };

    public static ArtistSummary Artist(string id, string name, string? musicBrainzId = null) =>
        new() { Id = id, Name = name, AlbumCount = 1, MusicBrainzId = musicBrainzId };
}

internal sealed class FakeCatalogue(IReadOnlyList<Song> songs, params ArtistSummary[] artists) : ILibraryCatalogue
{
    public Task<IReadOnlyList<ArtistSummary>> GetArtistsAsync(MusicScope scope, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ArtistSummary>>(artists);

    public Task<ArtistDetails?> FindArtistAsync(string artistId, MusicScope scope, CancellationToken cancellationToken) =>
        Task.FromResult(artists.FirstOrDefault(artist => artist.Id == artistId) is { } found ? new ArtistDetails(found, []) : null);

    public Task<AlbumDetails?> FindAlbumAsync(string albumId, MusicScope scope, CancellationToken cancellationToken) =>
        Task.FromResult<AlbumDetails?>(null);

    public Task<Song?> FindSongAsync(string songId, MusicScope scope, CancellationToken cancellationToken) =>
        Task.FromResult(songs.FirstOrDefault(song => song.Id == songId));

    public Task<IReadOnlyList<GenreCount>> GetGenresAsync(MusicScope scope, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<GenreCount>>([]);
}

internal sealed class FakeLists(IReadOnlyList<Song> songs, IReadOnlyList<ArtistSummary> artists) : ILibraryLists
{
    public Task<IReadOnlyList<AlbumSummary>> GetAlbumsAsync(AlbumQuery query, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<Song>> GetRandomSongsAsync(RandomSongQuery query, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<Song>> GetSongsByGenreAsync(GenreSongQuery query, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<ArtistSummary>> FindArtistsAsync(
        IReadOnlyList<string> ids,
        MusicScope scope,
        CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ArtistSummary>>(artists.Where(artist => ids.Contains(artist.Id)).ToList());

    public Task<IReadOnlyList<Song>> FindSongsAsync(IReadOnlyList<string> ids, MusicScope scope, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Song>>(songs.Where(song => ids.Contains(song.Id)).ToList());

    public Task<IReadOnlyList<string>> GetSongIdsByArtistAsync(string artistId, MusicScope scope, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<string>>(songs.Where(song => song.ArtistId == artistId).Select(song => song.Id).ToList());

    public Task<IReadOnlyList<string>> GetSongIdsByArtistNameAsync(string artistName, MusicScope scope, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<FoundFolder>> FindFoldersAsync(IReadOnlyList<string> ids, MusicScope scope, CancellationToken cancellationToken) =>
        throw new NotSupportedException();
}

internal sealed class FakeFolders(params Folder[] rootFolders) : ILibraryFolders
{
    public Task<IReadOnlyList<MusicRoot>> GetRootsAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<DateTimeOffset> GetLastChangedAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<FolderContents> GetRootContentsAsync(MusicScope scope, CancellationToken cancellationToken) =>
        Task.FromResult(new FolderContents(rootFolders, []));

    public Task<FolderListing?> FindFolderAsync(string folderId, MusicScope scope, CancellationToken cancellationToken) =>
        Task.FromResult<FolderListing?>(null);
}

internal sealed class FakeAudio(params string[] inScope) : ILibraryAudio
{
    public Task<IReadOnlyList<SongFile>> GetSongFilesAsync(string? afterSongId, int count, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<IReadOnlySet<string>> GetSongIdsAsync(MusicScope scope, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlySet<string>>(inScope.ToHashSet());
}

/// <summary>Remembers what it was asked, and answers what a test set.</summary>
internal sealed class FakeVectors : ISonicVectors
{
    public IReadOnlyList<Neighbour> Near { get; set; } = [];
    public IReadOnlyList<Neighbour>? Path { get; set; }
    public List<(IReadOnlyCollection<string> Songs, int Count, IReadOnlySet<string>? Among, bool LeavingOut)> Asked { get; } = [];

    public Task<IReadOnlyList<Neighbour>?> NearestAsync(string songId, int count, IReadOnlySet<string>? among, CancellationToken cancellationToken)
    {
        Asked.Add(([songId], count, among, false));
        return Task.FromResult<IReadOnlyList<Neighbour>?>(Near);
    }

    public Task<IReadOnlyList<Neighbour>> NearestToMiddleAsync(
        IReadOnlyCollection<string> songIds,
        int count,
        IReadOnlySet<string>? among,
        bool leavingOut,
        CancellationToken cancellationToken)
    {
        Asked.Add((songIds, count, among, leavingOut));
        return Task.FromResult(Near);
    }

    public Task<IReadOnlyList<Neighbour>?> PathAsync(string startSongId, string endSongId, int count, IReadOnlySet<string>? among, CancellationToken cancellationToken) =>
        Task.FromResult(Path);
}

internal sealed class FakeFacts : IOutsideFacts
{
    public Task<ArtistFacts?> FindArtistAsync(string musicBrainzId, CancellationToken cancellationToken) =>
        Task.FromResult<ArtistFacts?>(new("A band.", "https://wikipedia.test/band"));

    public Task<AlbumFacts?> FindAlbumAsync(string releaseMusicBrainzId, CancellationToken cancellationToken) =>
        Task.FromResult<AlbumFacts?>(null);
}
