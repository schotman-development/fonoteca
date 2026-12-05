using Fonoteca.Library.Browsing;

namespace Fonoteca.Library.Similarity;

/// <summary>
/// Songs that sound alike, from the analysis of their audio. A song not analysed has none: the
/// answer is then empty, and null only where the caller may see no such song.
/// </summary>
public interface ISonicSimilarity
{
    /// <summary>Up to <paramref name="count"/> other songs, the most similar first.</summary>
    Task<IReadOnlyList<SimilarSong>?> FindSimilarAsync(
        string songId,
        int count,
        MusicScope scope,
        CancellationToken cancellationToken);

    /// <summary>
    /// Up to <paramref name="count"/> songs leading from one to the other, both included, or empty
    /// where there is no way. Similarity is to the first.
    /// </summary>
    Task<IReadOnlyList<SimilarSong>?> FindPathAsync(
        string startSongId,
        string endSongId,
        int count,
        MusicScope scope,
        CancellationToken cancellationToken);
}

/// <summary><see cref="Similarity"/> runs from 0, nothing alike, to 1, the same song.</summary>
public sealed record SimilarSong(Song Song, double Similarity);
