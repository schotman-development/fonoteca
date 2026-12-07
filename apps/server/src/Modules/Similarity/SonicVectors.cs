using Fonoteca.Similarity.Storage;
using Microsoft.EntityFrameworkCore;

namespace Fonoteca.Similarity;

/// <summary>
/// Ranks the stored vectors of the current model when asked. Every request reads them all, which
/// costs seconds at 100,000 songs. ponytail: one reader; four in parts by song id if that is slow.
/// </summary>
internal sealed class SonicVectors(SimilarityOptions options, IDbContextFactory<SimilarityDbContext> database)
    : ISonicVectors
{
    /// <summary>The OpenSubsonic extension's own default.</summary>
    private const int MostPathSteps = 25;

    public async Task<IReadOnlyList<Neighbour>?> NearestAsync(
        string songId,
        int count,
        IReadOnlySet<string>? among,
        CancellationToken cancellationToken)
    {
        if (await FindAsync(songId, cancellationToken).ConfigureAwait(false) is not { } target)
        {
            return null;
        }

        var best = new TopScores(count);
        await foreach (var (id, values) in ReadAllAsync(cancellationToken).ConfigureAwait(false))
        {
            if (id != songId && (among is null || among.Contains(id)))
            {
                best.Add(id, Vectors.Dot(target, values));
            }
        }

        return best.Best.Select(found => new Neighbour(found.SongId, Vectors.AsSimilarity(found.Score))).ToList();
    }

    public async Task<IReadOnlyList<Neighbour>> NearestToMiddleAsync(
        IReadOnlyCollection<string> songIds,
        int count,
        IReadOnlySet<string>? among,
        bool leavingOut,
        CancellationToken cancellationToken)
    {
        var given = songIds.ToHashSet(StringComparer.Ordinal);
        var heard = (await FindManyAsync(songIds.ToList(), cancellationToken).ConfigureAwait(false)).Values.ToList();
        if (heard.Count == 0)
        {
            return [];
        }

        // The sum points where the mean does, and unit length is all the dot product asks for.
        var sum = new float[heard[0].Length];
        foreach (var values in heard)
        {
            for (var i = 0; i < sum.Length; i++)
            {
                sum[i] += values[i];
            }
        }

        if (Vectors.Normalised(sum) is not { } middle)
        {
            return [];
        }

        var best = new TopScores(count);
        await foreach (var (id, values) in ReadAllAsync(cancellationToken).ConfigureAwait(false))
        {
            if ((among is null || among.Contains(id)) && !(leavingOut && given.Contains(id)))
            {
                best.Add(id, Vectors.Dot(middle, values));
            }
        }

        return best.Best.Select(found => new Neighbour(found.SongId, Vectors.AsSimilarity(found.Score))).ToList();
    }

    public async Task<IReadOnlyList<Neighbour>?> PathAsync(
        string startSongId,
        string endSongId,
        int count,
        IReadOnlySet<string>? among,
        CancellationToken cancellationToken)
    {
        if (await FindAsync(startSongId, cancellationToken).ConfigureAwait(false) is not { } start
            || await FindAsync(endSongId, cancellationToken).ConfigureAwait(false) is not { } end)
        {
            return null;
        }

        if (startSongId == endSongId)
        {
            return [new Neighbour(startSongId, 1)];
        }

        var steps = Math.Clamp(count, 2, MostPathSteps);
        var points = Enumerable.Range(1, steps - 2)
            .Select(step => Vectors.Normalised(Vectors.Between(start, end, step / (float)(steps - 1))))
            .ToList();
        var nearest = points.Select(_ => new TopScores(1)).ToList();
        await foreach (var (id, values) in ReadAllAsync(cancellationToken).ConfigureAwait(false))
        {
            if (id == startSongId || id == endSongId || (among is not null && !among.Contains(id)))
            {
                continue;
            }

            for (var step = 0; step < points.Count; step++)
            {
                if (points[step] is { } point)
                {
                    nearest[step].Add(id, Vectors.Dot(point, values));
                }
            }
        }

        // A song nearest two steps stays at the first, so a path can be shorter than asked for.
        var chosen = nearest.SelectMany(step => step.Best.Select(found => found.SongId)).Distinct().ToList();
        var path = new List<string> { startSongId };
        path.AddRange(chosen);
        path.Add(endSongId);
        var vectors = await FindManyAsync(path, cancellationToken).ConfigureAwait(false);
        return path.Select(id => new Neighbour(id, Vectors.AsSimilarity(Vectors.Dot(start, vectors[id])))).ToList();
    }

    private async Task<float[]?> FindAsync(string songId, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        return await context.Vectors.AsNoTracking()
            .Where(row => row.SongId == songId && row.Model == options.Model)
            .Select(row => row.Values)
            .SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task<Dictionary<string, float[]>> FindManyAsync(
        List<string> songIds,
        CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var rows = await context.Vectors.AsNoTracking()
            .Where(row => songIds.Contains(row.SongId) && row.Model == options.Model && row.Values != null)
            .Select(row => new { row.SongId, Values = row.Values! })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows.ToDictionary(row => row.SongId, row => row.Values);
    }

    private async IAsyncEnumerable<(string SongId, float[] Values)> ReadAllAsync(
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var rows = context.Vectors.AsNoTracking()
            .Where(row => row.Model == options.Model && row.Values != null)
            .Select(row => new { row.SongId, Values = row.Values! });
        await foreach (var row in rows.AsAsyncEnumerable().WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            yield return (row.SongId, row.Values);
        }
    }
}
