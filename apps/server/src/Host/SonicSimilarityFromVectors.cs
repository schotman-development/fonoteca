using Fonoteca.Library.Browsing;
using Fonoteca.Library.Lists;
using Fonoteca.Library.Similarity;
using Fonoteca.Similarity;

namespace Fonoteca.Host;

/// <summary>
/// Answers the library's sonic questions from the vectors, within the caller's scope: modules do not
/// reference each other. A song not listened to yet has no neighbours.
/// </summary>
internal sealed class SonicSimilarityFromVectors(
    ISonicVectors vectors,
    ILibraryCatalogue catalogue,
    ILibraryLists lists,
    ILibraryAudio audio) : ISonicSimilarity
{
    public async Task<IReadOnlyList<SimilarSong>?> FindSimilarAsync(
        string songId,
        int count,
        MusicScope scope,
        CancellationToken cancellationToken)
    {
        if (await catalogue.FindSongAsync(songId, scope, cancellationToken).ConfigureAwait(false) is null)
        {
            return null;
        }

        var among = await AmongAsync(scope, cancellationToken).ConfigureAwait(false);
        var found = await vectors.NearestAsync(songId, count, among, cancellationToken).ConfigureAwait(false);
        return await SongsAsync(found, scope, cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<SimilarSong>?> FindPathAsync(
        string startSongId,
        string endSongId,
        int count,
        MusicScope scope,
        CancellationToken cancellationToken)
    {
        if (await catalogue.FindSongAsync(startSongId, scope, cancellationToken).ConfigureAwait(false) is null
            || await catalogue.FindSongAsync(endSongId, scope, cancellationToken).ConfigureAwait(false) is null)
        {
            return null;
        }

        var among = await AmongAsync(scope, cancellationToken).ConfigureAwait(false);
        var found = await vectors.PathAsync(startSongId, endSongId, count, among, cancellationToken)
            .ConfigureAwait(false);
        return await SongsAsync(found, scope, cancellationToken).ConfigureAwait(false);
    }

    private async Task<IReadOnlySet<string>?> AmongAsync(MusicScope scope, CancellationToken cancellationToken) =>
        scope.RootIds is null ? null : await audio.GetSongIdsAsync(scope, cancellationToken).ConfigureAwait(false);

    private async Task<IReadOnlyList<SimilarSong>> SongsAsync(
        IReadOnlyList<Neighbour>? found,
        MusicScope scope,
        CancellationToken cancellationToken)
    {
        if (found is null or [])
        {
            return [];
        }

        var songs = (await lists.FindSongsAsync(found.Select(near => near.SongId).ToList(), scope, cancellationToken)
            .ConfigureAwait(false)).ToDictionary(song => song.Id);
        return found.Where(near => songs.ContainsKey(near.SongId))
            .Select(near => new SimilarSong(songs[near.SongId], near.Similarity))
            .ToList();
    }
}
