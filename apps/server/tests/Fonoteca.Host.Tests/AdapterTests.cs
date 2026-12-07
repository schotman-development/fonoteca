using Fonoteca.Library.Browsing;
using Fonoteca.Library.Insights;
using Fonoteca.Similarity;

namespace Fonoteca.Host.Tests;

public sealed class AdapterTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static readonly Song[] Songs =
    [
        Host.Tests.Songs.Of("own-1", "a-1"),
        Host.Tests.Songs.Of("own-2", "a-1"),
        Host.Tests.Songs.Of("x-1", "a-2"),
        Host.Tests.Songs.Of("x-2", "a-2"),
        Host.Tests.Songs.Of("y-1", "a-3"),
        Host.Tests.Songs.Of("none-1", "a-4"),
    ];

    private static readonly ArtistSummary[] Artists =
    [
        Host.Tests.Songs.Artist("a-1", "Band", "6d2c3f0e-1111-4111-8111-111111111111"),
        Host.Tests.Songs.Artist("a-2", "Nearby"),
        Host.Tests.Songs.Artist("a-3", "Further"),
    ];

    private static InsightsFromOutside Insights(FakeVectors vectors, params Folder[] rootFolders) =>
        new(new FakeCatalogue(Songs, Artists), new FakeFolders(rootFolders), new FakeLists(Songs, Artists), vectors, new FakeAudio("own-1", "x-1"), new FakeFacts());

    private static List<Neighbour> Neighbours(params (string Song, double Similarity)[] near) =>
        near.Select(each => new Neighbour(each.Song, each.Similarity)).ToList();

    [Fact]
    public async Task SimilarArtistsAreWeighedBySummedSimilarityLeavingTheArtistsOwnSongsOut()
    {
        var vectors = new FakeVectors { Near = Neighbours(("x-1", 0.9), ("y-1", 0.8), ("x-2", 0.7), ("none-1", 0.6)) };

        var insight = await Insights(vectors).FindArtistInsightAsync("a-1", new(5, false, MusicScope.Everything), Cancel);

        Assert.Equal(["Nearby", "Further"], insight!.SimilarArtists.Select(similar => similar.Name));
        var asked = Assert.Single(vectors.Asked);
        Assert.True(asked.LeavingOut);
        Assert.Equal(["own-1", "own-2"], asked.Songs.Order());
    }

    [Fact]
    public async Task ASimilarArtistGetsTheFolderOfItsNameInARootSoAFolderClientCanFollowIt()
    {
        var vectors = new FakeVectors { Near = Neighbours(("x-1", 0.9)) };
        var folder = new Folder { Id = "fo-1", Name = "nearby", Added = DateTimeOffset.UnixEpoch };

        var insight = await Insights(vectors, folder).FindArtistInsightAsync("a-1", new(5, false, MusicScope.Everything), Cancel);

        var similar = Assert.Single(insight!.SimilarArtists);
        Assert.Equal("fo-1", similar.Folder!.Id);
        Assert.Equal("a-2", similar.Artist!.Id);
    }

    [Fact]
    public async Task TheBiographyComesFromTheOutsideFactsOfTheArtistsMusicBrainzId()
    {
        var insight = await Insights(new FakeVectors()).FindArtistInsightAsync("a-1", new(5, false, MusicScope.Everything), Cancel);

        Assert.Equal("A band.", insight!.Biography);
        Assert.Equal("https://wikipedia.test/band", insight.ExternalUrl);
    }

    [Fact]
    public async Task SimilarSongsKeepTheOrderOfTheVectorsAndMayHoldTheArtistsOwn()
    {
        var vectors = new FakeVectors { Near = Neighbours(("x-1", 0.9), ("own-1", 0.8), ("gone", 0.7)) };

        var songs = await Insights(vectors).FindSimilarSongsAsync("a-1", 10, MusicScope.Everything, Cancel);

        Assert.Equal(["x-1", "own-1"], songs!.Select(song => song.Id));
        Assert.False(vectors.Asked[0].LeavingOut);
    }

    [Fact]
    public async Task WithinAScopeOnlyTheSongsOfThatScopeAreAmongThoseRanked()
    {
        var vectors = new FakeVectors();

        await Insights(vectors).FindSimilarSongsAsync("a-1", 10, new MusicScope([1]), Cancel);

        Assert.Equal(["own-1", "x-1"], vectors.Asked[0].Among!.Order());
    }

    [Fact]
    public async Task AnUnknownIdIsNothingAndNotAnEmptyAnswer()
    {
        Assert.Null(await Insights(new FakeVectors()).FindArtistInsightAsync("nope", new(5, false, MusicScope.Everything), Cancel));
        Assert.Null(await Insights(new FakeVectors()).FindSimilarSongsAsync("nope", 10, MusicScope.Everything, Cancel));
    }

    [Fact]
    public async Task SonicNeighboursAreTheLibrarysSongsWithTheirSimilarity()
    {
        var vectors = new FakeVectors { Near = Neighbours(("x-1", 0.9), ("gone", 0.5)) };
        var sonic = new SonicSimilarityFromVectors(vectors, new FakeCatalogue(Songs, Artists), new FakeLists(Songs, Artists), new FakeAudio());

        var found = await sonic.FindSimilarAsync("own-1", 5, MusicScope.Everything, Cancel);

        var near = Assert.Single(found!);
        Assert.Equal("x-1", near.Song.Id);
        Assert.Equal(0.9, near.Similarity);
    }

    [Fact]
    public async Task APathBetweenSongsNeitherListenedToIsEmpty()
    {
        var sonic = new SonicSimilarityFromVectors(new FakeVectors(), new FakeCatalogue(Songs, Artists), new FakeLists(Songs, Artists), new FakeAudio());

        Assert.Empty((await sonic.FindPathAsync("own-1", "x-1", 5, MusicScope.Everything, Cancel))!);
    }
}
