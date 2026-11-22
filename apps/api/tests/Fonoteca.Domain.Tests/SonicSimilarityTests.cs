using Fonoteca.Domain.Catalogue;

namespace Fonoteca.Domain.Tests;

public class SonicSimilarityTests
{
    [Fact]
    public void CosineIsOneForTheSameDirectionAndZeroAtRightAngles()
    {
        Assert.Equal(1, SonicSimilarity.Cosine([1, 2], [2, 4]), 6);
        Assert.Equal(0, SonicSimilarity.Cosine([1, 0], [0, 1]), 6);
        Assert.Equal(-1, SonicSimilarity.Cosine([1, 0], [-1, 0]), 6);
    }

    [Fact]
    public void CosineIsZeroForZeroVectorsAndForLengthsThatDiffer()
    {
        Assert.Equal(0, SonicSimilarity.Cosine([0, 0], [1, 1]));
        Assert.Equal(0, SonicSimilarity.Cosine([1, 1], [1, 1, 1]));
    }

    [Fact]
    public void NearestIsNearestFirstAndLeavesOutSongsWithoutAVector()
    {
        var songs = new (string, float[]?)[] { ("far", [0, 1]), ("none", null), ("near", [1, 0.1f]), ("same", [1, 0]) };

        var result = SonicSimilarity.Nearest([1, 0], songs, 10);

        Assert.Equal(["same", "near", "far"], result.Select(n => n.Key));
    }

    [Fact]
    public void NearestKeepsInputOrderOnTiesAndStopsAtTheCount()
    {
        var songs = new (string, float[]?)[] { ("b", [1, 0]), ("a", [2, 0]), ("c", [3, 0]) };

        Assert.Equal(["b", "a"], SonicSimilarity.Nearest([1, 0], songs, 2).Select(n => n.Key));
        Assert.Empty(SonicSimilarity.Nearest([1, 0], songs, 0));
    }

    [Fact]
    public void CentroidIsTheNormalisedMean()
    {
        var centroid = SonicSimilarity.Centroid([[2, 0], null, [0, 2]]);

        Assert.NotNull(centroid);
        Assert.Equal(Math.Sqrt(0.5), centroid[0], 5);
        Assert.Equal(Math.Sqrt(0.5), centroid[1], 5);
    }

    [Fact]
    public void CentroidIsNullWithoutVectorsAndSkipsAnotherLength()
    {
        Assert.Null(SonicSimilarity.Centroid([null, null]));
        var centroid = SonicSimilarity.Centroid([[1, 0], [1, 1, 1]]);

        Assert.NotNull(centroid);
        Assert.Equal([1f, 0f], centroid);
    }
}
