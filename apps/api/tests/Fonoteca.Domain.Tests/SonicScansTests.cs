using Fonoteca.Domain.Catalogue;

namespace Fonoteca.Domain.Tests;

public class SonicScansTests
{
    [Fact]
    public void ClosestKeepsTheNearestCountNearestFirstAndTiesInArrivalOrder()
    {
        var closest = new SonicScans.Closest<string>([1, 0], 3);

        closest.Offer("far", [0, 1]);
        closest.Offer("tieB", [1, 0]);
        closest.Offer("near", [1, 0.1f]);
        closest.Offer("tieA", [2, 0]);
        closest.Offer("tieC", [3, 0]);

        Assert.Equal(["tieB", "tieA", "tieC"], closest.Result().Select(n => n.Key));
    }

    [Fact]
    public void ClosestOfNothingOrOfCountZeroIsEmpty()
    {
        Assert.Empty(new SonicScans.Closest<string>([1, 0], 3).Result());

        var none = new SonicScans.Closest<string>([1, 0], 0);
        none.Offer("a", [1, 0]);
        Assert.Empty(none.Result());
    }

    [Fact]
    public void ClosestAgreesWithNearestOverTheSameSongs()
    {
        var songs = Enumerable.Range(0, 50)
            .Select(i => ($"s{i}", (float[]?)[MathF.Sin(i), MathF.Cos(i * 0.7f), i % 5]))
            .ToList();

        var closest = new SonicScans.Closest<string>([1, 0.5f, 0.2f], 7);
        foreach (var (key, vector) in songs) closest.Offer(key, vector!);

        Assert.Equal(
            SonicSimilarity.Nearest([1, 0.5f, 0.2f], songs, 7).Select(n => n.Key),
            closest.Result().Select(n => n.Key));
    }

    [Fact]
    public void ThePathPicksTheSongNearestEachStepInOrderAndNeverTheSameTwice()
    {
        var path = new SonicScans.Path<string>([1, 0], [0, 1], 2);

        foreach (var (key, vector) in new (string, float[])[] { ("start", [1, 0]), ("a", [0.8f, 0.2f]), ("b", [0.5f, 0.5f]), ("c", [0.2f, 0.8f]), ("end", [0, 1]) })
        {
            path.Offer(key, vector);
        }

        // Steps at a third and two thirds: the ends themselves are nearer the
        // lines' ends than their steps, but a step's own nearest is a middle song.
        Assert.Equal(["a", "c"], path.Result().Select(key => key).Where(key => key is "a" or "c"));

        var one = new SonicScans.Path<string>([1, 0], [0, 1], 2);
        one.Offer("only", [0.5f, 0.5f]);
        Assert.Equal(["only"], one.Result());
    }

    [Fact]
    public void ThePathSkipsSongsOfAnotherLengthAndZeroVectors()
    {
        var path = new SonicScans.Path<string>([1, 0], [0, 1], 1);
        path.Offer("long", [1, 1, 1]);
        path.Offer("zero", [0, 0]);

        Assert.Empty(path.Result());
    }

    [Fact]
    public void TheCentroidIsTheUnitMeanAndNullWhereNothingOrCancelling()
    {
        var centroid = new SonicScans.Centroid();
        Assert.Null(centroid.Result());

        centroid.Add([3, 0]);
        centroid.Add([0, 3]);
        centroid.Add([1, 1, 1]);

        var result = centroid.Result()!;
        Assert.Equal(Math.Sqrt(0.5), result[0], 5);
        Assert.Equal(Math.Sqrt(0.5), result[1], 5);

        var cancelling = new SonicScans.Centroid();
        cancelling.Add([1, 0]);
        cancelling.Add([-1, 0]);
        Assert.Null(cancelling.Result());
    }
}
