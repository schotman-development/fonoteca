using Fonoteca.Library.Browsing;
using Fonoteca.Library.Insights;
using Fonoteca.Library.Similarity;

namespace Fonoteca.Host;

/// <summary>
/// Nothing known beyond the files, until the library asks anybody else or analyses audio: empty
/// about what the library holds, null about what it does not.
/// </summary>
internal sealed class StandInInsights(ILibraryCatalogue catalogue, ILibraryFolders folders)
    : ILibraryInsights, ISonicSimilarity
{
    public async Task<IReadOnlyList<SimilarSong>?> FindSimilarAsync(
        string songId,
        int count,
        MusicScope scope,
        CancellationToken cancellationToken) =>
        await catalogue.FindSongAsync(songId, scope, cancellationToken).ConfigureAwait(false) is null ? null : [];

    public async Task<IReadOnlyList<SimilarSong>?> FindPathAsync(
        string startSongId,
        string endSongId,
        int count,
        MusicScope scope,
        CancellationToken cancellationToken) =>
        await catalogue.FindSongAsync(startSongId, scope, cancellationToken).ConfigureAwait(false) is null
        || await catalogue.FindSongAsync(endSongId, scope, cancellationToken).ConfigureAwait(false) is null
            ? null
            : [];

    public async Task<ArtistInsight?> FindArtistInsightAsync(
        string id,
        SimilarArtistQuery query,
        CancellationToken cancellationToken) =>
        await IsHeldAsync(id, query.Scope, cancellationToken).ConfigureAwait(false) ? new ArtistInsight() : null;

    public async Task<AlbumInsight?> FindAlbumInsightAsync(
        string id,
        MusicScope scope,
        CancellationToken cancellationToken) =>
        // A client browsing folders asks about an album by its folder.
        await IsHeldAsync(id, scope, cancellationToken).ConfigureAwait(false) ? new AlbumInsight() : null;

    public async Task<IReadOnlyList<Song>?> FindSimilarSongsAsync(
        string id,
        int count,
        MusicScope scope,
        CancellationToken cancellationToken) =>
        await IsHeldAsync(id, scope, cancellationToken).ConfigureAwait(false) ? [] : null;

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

    /// <summary>An artist, an artist folder, an album or a song.</summary>
    private async Task<bool> IsHeldAsync(string id, MusicScope scope, CancellationToken cancellationToken) =>
        await catalogue.FindArtistAsync(id, scope, cancellationToken).ConfigureAwait(false) is not null
        || await folders.FindFolderAsync(id, scope, cancellationToken).ConfigureAwait(false) is not null
        || await catalogue.FindAlbumAsync(id, scope, cancellationToken).ConfigureAwait(false) is not null
        || await catalogue.FindSongAsync(id, scope, cancellationToken).ConfigureAwait(false) is not null;
}
