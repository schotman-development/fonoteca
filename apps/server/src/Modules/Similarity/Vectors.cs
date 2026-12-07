using System.Numerics;

namespace Fonoteca.Similarity;

/// <summary>The arithmetic of vectors of unit length, where the cosine of two is their dot product.</summary>
internal static class Vectors
{
    /// <summary>The vector at unit length; null for one that points nowhere or is not a number.</summary>
    public static float[]? Normalised(float[] values)
    {
        var length = MathF.Sqrt(Dot(values, values));
        return float.IsFinite(length) && length > 0 ? values.Select(value => value / length).ToArray() : null;
    }

    public static float Dot(ReadOnlySpan<float> left, ReadOnlySpan<float> right)
    {
        var lanes = Vector<float>.Count;
        var sum = Vector<float>.Zero;
        var i = 0;
        for (; i <= left.Length - lanes; i += lanes)
        {
            sum += new Vector<float>(left[i..]) * new Vector<float>(right[i..]);
        }

        var total = Vector.Sum(sum);
        for (; i < left.Length; i++)
        {
            total += left[i] * right[i];
        }

        return total;
    }

    /// <summary>The point at <paramref name="along"/> (0 to 1) of the way from one vector to the other.</summary>
    public static float[] Between(float[] from, float[] to, float along) =>
        from.Zip(to, (start, end) => (start * (1 - along)) + (end * along)).ToArray();

    /// <summary>A cosine as a similarity: opposite songs are 0, not -1.</summary>
    public static double AsSimilarity(float cosine) => Math.Clamp(cosine, 0, 1);
}
