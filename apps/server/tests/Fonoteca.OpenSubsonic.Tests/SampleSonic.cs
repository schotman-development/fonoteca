using Fonoteca.Library.Browsing;
using Fonoteca.Library.Similarity;

namespace Fonoteca.OpenSubsonic.Tests;

/// <summary>Analyses nothing unless told what to answer for <c>so-1</c>; no other song is held.</summary>
internal sealed class SampleSonic : ISonicSimilarity
{
    public IReadOnlyList<SimilarSong> Answer { get; init; } = [];

    /// <summary>The count each question asked for.</summary>
    public List<int> AskedCounts { get; } = [];

    public Task<IReadOnlyList<SimilarSong>?> FindSimilarAsync(
        string songId,
        int count,
        MusicScope scope,
        CancellationToken cancellationToken) => Find(songId == "so-1", count);

    public Task<IReadOnlyList<SimilarSong>?> FindPathAsync(
        string startSongId,
        string endSongId,
        int count,
        MusicScope scope,
        CancellationToken cancellationToken) => Find(startSongId == "so-1" && endSongId == "so-1", count);

    private Task<IReadOnlyList<SimilarSong>?> Find(bool isHeld, int count)
    {
        AskedCounts.Add(count);
        return Task.FromResult(isHeld ? Answer : null);
    }
}
