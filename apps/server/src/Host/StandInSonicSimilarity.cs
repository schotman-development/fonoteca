using Fonoteca.Library.Browsing;
using Fonoteca.Library.Similarity;

namespace Fonoteca.Host;

/// <summary>
/// No song is like another until audio is analysed: empty about what the library holds, null about
/// what it does not.
/// </summary>
internal sealed class StandInSonicSimilarity(ILibraryCatalogue catalogue) : ISonicSimilarity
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
}
