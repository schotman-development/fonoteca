namespace Fonoteca.Similarity;

/// <summary>The best few of a stream of scores, held while it passes; ties go to the earlier id.</summary>
internal sealed class TopScores(int count)
{
    private readonly List<(string SongId, float Score)> _best = [];

    public void Add(string songId, float score)
    {
        if (count <= 0 || (_best.Count == count && !IsBetter((songId, score), _best[^1])))
        {
            return;
        }

        var place = _best.FindIndex(held => IsBetter((songId, score), held));
        _best.Insert(place < 0 ? _best.Count : place, (songId, score));
        if (_best.Count > count)
        {
            _best.RemoveAt(count);
        }
    }

    public IReadOnlyList<(string SongId, float Score)> Best => _best;

    private static bool IsBetter((string SongId, float Score) left, (string SongId, float Score) right) =>
        left.Score > right.Score
        || (left.Score == right.Score && string.CompareOrdinal(left.SongId, right.SongId) < 0);
}
