namespace Fonoteca.Domain.Catalogue;

/// <summary>
/// How alike two songs sound, from the vectors a neural network made of their audio.
/// </summary>
/// <remarks>
/// Answers, never rankings: the vectors are stored, and this ordering is
/// computed when asked, so changing it needs no second decode. Only vectors of
/// one model compare — the caller hands in a set made by one.
/// </remarks>
public static class SonicSimilarity
{
    /// <summary>A song and how close it is to what was asked about, 1 being the same direction.</summary>
    public sealed record Neighbour<TKey>(TKey Key, double Cosine);

    /// <summary>The cosine of the angle between two vectors; 0 where either is all zeros or the lengths differ.</summary>
    public static double Cosine(IReadOnlyList<float> left, IReadOnlyList<float> right)
    {
        if (left.Count != right.Count)
        {
            return 0;
        }

        double dot = 0, leftSquares = 0, rightSquares = 0;
        for (var i = 0; i < left.Count; i++)
        {
            dot += (double)left[i] * right[i];
            leftSquares += (double)left[i] * left[i];
            rightSquares += (double)right[i] * right[i];
        }

        return leftSquares == 0 || rightSquares == 0 ? 0 : dot / Math.Sqrt(leftSquares * rightSquares);
    }

    /// <summary>
    /// The <paramref name="count"/> songs closest to <paramref name="target"/>, nearest first.
    /// Songs with no vector are left out, and equal distances keep the order the songs came in.
    /// </summary>
    public static IReadOnlyList<Neighbour<TKey>> Nearest<TKey>(
        IReadOnlyList<float> target,
        IEnumerable<(TKey Key, float[]? Vector)> songs,
        int count) =>
        count <= 0
            ? []
            : songs
                .Where(song => song.Vector is not null)
                .Select(song => new Neighbour<TKey>(song.Key, Cosine(target, song.Vector!)))
                .OrderByDescending(neighbour => neighbour.Cosine) // stable, so ties keep input order
                .Take(count)
                .ToList();

    /// <summary>
    /// The unit-length mean of an artist's song vectors, or null where none has one.
    /// Songs whose length differs from the first's are left out, so a model change cannot blend.
    /// </summary>
    public static float[]? Centroid(IEnumerable<float[]?> songVectors)
    {
        var centroid = new SonicScans.Centroid();
        foreach (var vector in songVectors)
        {
            if (vector is not null) centroid.Add(vector);
        }

        return centroid.Result();
    }
}
