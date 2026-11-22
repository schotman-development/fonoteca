using System.Numerics;

namespace Fonoteca.Domain.Catalogue;

/// <summary>
/// The sonic rules for a library read one song at a time: each takes songs
/// as they stream past and keeps only what its answer needs, so a hundred
/// thousand 1280-number vectors (half a gigabyte) are never held at once.
/// </summary>
/// <remarks>
/// Answers, never rankings, as <see cref="SonicSimilarity"/> says: these are
/// the same rules over a stream instead of a list.
/// </remarks>
public static class SonicScans
{
    /// <summary>
    /// The songs closest to one target, nearest first; equal distances keep the
    /// order the songs were offered in.
    /// </summary>
    public sealed class Closest<TKey>(float[] target, int count)
    {
        // A min-heap on (cosine, -arrival): the root is the worst kept song,
        // and of two equal ones the later arrival is the one dropped.
        private readonly PriorityQueue<TKey, (double Cosine, long Arrival)> _kept = new();
        private readonly float _targetLength = MathF.Sqrt(Dot(target, target));
        private long _arrivals;

        public void Offer(TKey key, float[] vector)
        {
            if (count <= 0) return;

            Keep(key, CosineToTarget(vector));
        }

        /// <summary>Takes in what another scan of the same target kept, as when a library is read in parts.</summary>
        public void Merge(Closest<TKey> other)
        {
            foreach (var song in other.Result())
            {
                Keep(song.Key, song.Cosine);
            }
        }

        private void Keep(TKey key, double cosine)
        {
            var priority = (cosine, -_arrivals++);

            if (_kept.Count < count)
            {
                _kept.Enqueue(key, priority);
            }
            else if (_kept.TryPeek(out _, out var worst) && priority.Item1.CompareTo(worst.Cosine) > 0)
            {
                _kept.DequeueEnqueue(key, priority);
            }
        }

        // The same answer as SonicSimilarity.Cosine, with the target's length
        // taken once and the sums in lanes: this runs once per song held.
        private double CosineToTarget(float[] vector)
        {
            if (vector.Length != target.Length) return 0;

            var length = MathF.Sqrt(Dot(vector, vector));
            return length == 0 || _targetLength == 0 ? 0 : Dot(target, vector) / (_targetLength * length);
        }

        public IReadOnlyList<SonicSimilarity.Neighbour<TKey>> Result()
        {
            var ranked = new List<(TKey Key, double Cosine, long Arrival)>(_kept.Count);
            var copy = new PriorityQueue<TKey, (double Cosine, long Arrival)>(_kept.UnorderedItems);

            while (copy.TryDequeue(out var key, out var priority))
            {
                ranked.Add((key, priority.Cosine, -priority.Arrival));
            }

            return ranked
                .OrderByDescending(song => song.Cosine)
                .ThenBy(song => song.Arrival)
                .Select(song => new SonicSimilarity.Neighbour<TKey>(song.Key, song.Cosine))
                .ToList();
        }
    }

    /// <summary>
    /// The songs that sit at even steps along the straight line from one song's
    /// vector to another's, each the song nearest its step.
    /// </summary>
    /// <remarks>
    /// <b>Not a graph search.</b> A walk over each song's nearest neighbours
    /// would rescan the library once per step; this is one scan however many
    /// steps there are. A step is the mean of the two unit vectors, weighted by
    /// how far along the line it is, and its nearest song is by cosine. A song
    /// nearest two steps keeps the first, so a path can be shorter than asked.
    /// </remarks>
    public sealed class Path<TKey>(float[] start, float[] end, int steps)
        where TKey : notnull
    {
        private readonly float[][] _targets = Targets(start, end, steps);
        private readonly (TKey? Key, float Cosine)[] _best =
            Enumerable.Repeat<(TKey?, float)>((default, float.MinValue), steps).ToArray();

        public void Offer(TKey key, float[] vector)
        {
            var length = MathF.Sqrt(Dot(vector, vector));
            if (length == 0 || vector.Length != start.Length) return;

            for (var step = 0; step < _targets.Length; step++)
            {
                var cosine = Dot(_targets[step], vector) / length;
                if (cosine > _best[step].Cosine) _best[step] = (key, cosine);
            }
        }

        /// <summary>Takes in what another scan of the same two songs found, as when a library is read in parts.</summary>
        public void Merge(Path<TKey> other)
        {
            for (var step = 0; step < _best.Length; step++)
            {
                if (other._best[step].Cosine > _best[step].Cosine) _best[step] = other._best[step];
            }
        }

        /// <summary>The songs found, in step order, each once; fewer than the steps where one won twice or the library ran out.</summary>
        public IReadOnlyList<TKey> Result() =>
            _best
                .Where(best => best.Key is not null)
                .Select(best => best.Key!)
                .Distinct()
                .ToList();

        private static float[][] Targets(float[] from, float[] to, int steps)
        {
            var fromUnit = Unit(from);
            var toUnit = Unit(to);

            return Enumerable.Range(1, steps)
                .Select(step =>
                {
                    var along = (float)step / (steps + 1);
                    var blended = new float[from.Length];
                    for (var i = 0; i < blended.Length; i++)
                    {
                        blended[i] = (1 - along) * fromUnit[i] + along * toUnit[i];
                    }

                    return Unit(blended);
                })
                .ToArray();
        }
    }

    /// <summary>The unit-length mean of the vectors offered, built one at a time.</summary>
    public sealed class Centroid
    {
        private double[]? _sum;

        /// <summary>Vectors whose length differs from the first's are left out, so a model change cannot blend.</summary>
        public void Add(float[] vector)
        {
            _sum ??= new double[vector.Length];
            if (vector.Length != _sum.Length) return;

            for (var i = 0; i < vector.Length; i++)
            {
                _sum[i] += vector[i];
            }
        }

        /// <summary>Null where none was offered or they cancel out.</summary>
        public float[]? Result()
        {
            if (_sum is null) return null;

            var length = Math.Sqrt(_sum.Sum(x => x * x));
            return length == 0 ? null : _sum.Select(x => (float)(x / length)).ToArray();
        }
    }

    private static float[] Unit(float[] vector)
    {
        var length = MathF.Sqrt(Dot(vector, vector));
        return length == 0 ? vector : vector.Select(x => x / length).ToArray();
    }

    private static float Dot(float[] left, float[] right)
    {
        var lanes = Vector<float>.Count;
        var sum = Vector<float>.Zero;
        var i = 0;
        for (; i <= left.Length - lanes; i += lanes)
        {
            sum += new Vector<float>(left, i) * new Vector<float>(right, i);
        }

        var total = Vector.Sum(sum);
        for (; i < left.Length; i++)
        {
            total += left[i] * right[i];
        }

        return total;
    }
}
