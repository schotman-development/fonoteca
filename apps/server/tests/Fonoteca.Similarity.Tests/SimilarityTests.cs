using Fonoteca.Similarity.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fonoteca.Similarity.Tests;

public sealed class SimilarityTests(Postgres postgres)
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public void ScoresKeepTheBestFewWithTiesToTheEarlierId()
    {
        var best = new TopScores(2);
        best.Add("c", 0.5f);
        best.Add("b", 0.9f);
        best.Add("a", 0.5f);
        best.Add("d", 0.1f);

        Assert.Equal(["b", "a"], best.Best.Select(found => found.SongId));
    }

    [Fact]
    public void AVectorIsMadeUnitLengthAndOneThatPointsNowhereIsNone()
    {
        var unit = Vectors.Normalised([3, 4])!;

        Assert.Equal(1, Vectors.Dot(unit, unit), 5);
        Assert.Null(Vectors.Normalised([0, 0]));
        Assert.Null(Vectors.Normalised([float.NaN, 1]));
    }

    [Fact]
    public async Task OnlySongsWithoutAVectorAreListenedToAndEachIsSavedAsItIsDone()
    {
        await using var test = await Test.CreateAsync(postgres);
        test.Songs.AddRange(test.File("a"), test.File("b"));
        test.Embedder.Answers["a"] = [1, 0];
        test.Embedder.Answers["b"] = [0, 2];
        await test.Listening.ListenToAllAsync(Cancel);
        test.Embedder.Heard.Clear();
        test.Songs.Add(test.File("c"));
        test.Embedder.Answers["c"] = [1, 1];

        await test.Listening.ListenToAllAsync(Cancel);

        Assert.Equal(["c"], test.Embedder.Heard);
        var near = await test.Vectors.NearestAsync("a", 5, null, Cancel);
        Assert.Equal(["c", "b"], near!.Select(found => found.SongId));
    }

    [Fact]
    public async Task ASongTheModelCannotHearIsNotAskedAgainAndOneWithoutAFileIsLeftForLater()
    {
        await using var test = await Test.CreateAsync(postgres);
        test.Songs.AddRange(test.File("a"), new SongToHear("gone", Path.Combine(test.Folder, "gone")));
        test.Embedder.Unreadable.Add("a");

        await test.Listening.ListenToAllAsync(Cancel);
        test.Embedder.Heard.Clear();
        await test.Listening.ListenToAllAsync(Cancel);

        Assert.Empty(test.Embedder.Heard);
        using var context = test.Context();
        var row = Assert.Single(context.Vectors);
        Assert.Equal("a", row.SongId);
        Assert.Null(row.Values);
    }

    [Fact]
    public async Task ASongTheModelCrashesOnIsLeftForLaterAndSeveralInARowEndTheRun()
    {
        await using var test = await Test.CreateAsync(postgres);
        test.Songs.AddRange(test.File("a"), test.File("b"), test.File("c"), test.File("d"));
        test.Embedder.Crashing.UnionWith(["a", "b", "c"]);

        await Assert.ThrowsAsync<EmbedderUnavailableException>(() => test.Listening.ListenToAllAsync(Cancel));

        using var context = test.Context();
        Assert.Empty(context.Vectors);
        Assert.DoesNotContain("d", test.Embedder.Heard);
    }

    [Fact]
    public async Task OneCrashAmongGoodSongsIsAskedAgainNextRunAndStopsNothing()
    {
        await using var test = await Test.CreateAsync(postgres);
        test.Songs.AddRange(test.File("a"), test.File("b"));
        test.Embedder.Crashing.Add("a");

        await test.Listening.ListenToAllAsync(Cancel);

        using var context = test.Context();
        Assert.Equal("b", Assert.Single(context.Vectors).SongId);
    }

    [Fact]
    public async Task VectorsOfSongsTheLibraryNoLongerHoldAreDroppedButNotWhenItHoldsNone()
    {
        await using var test = await Test.CreateAsync(postgres);
        var gone = test.File("a");
        test.Songs.AddRange(gone, test.File("b"));
        await test.Listening.ListenToAllAsync(Cancel);

        test.Songs.Remove(gone);
        await test.Listening.ListenToAllAsync(Cancel);
        using (var context = test.Context())
        {
            Assert.Equal("b", Assert.Single(context.Vectors).SongId);
        }

        test.Songs.Clear();
        await test.Listening.ListenToAllAsync(Cancel);
        using var after = test.Context();
        Assert.Single(after.Vectors);
    }

    [Fact]
    public async Task AModelThatCannotBeRunEndsTheRunAndSavesNothing()
    {
        await using var test = await Test.CreateAsync(postgres);
        test.Songs.Add(test.File("a"));
        test.Embedder.Broken = true;

        await Assert.ThrowsAsync<EmbedderUnavailableException>(() => test.Listening.ListenToAllAsync(Cancel));

        using var context = test.Context();
        Assert.Empty(context.Vectors);
    }

    [Fact]
    public async Task ANewModelHearsEverySongAgainAndNeverComparesWithTheOldOne()
    {
        await using var test = await Test.CreateAsync(postgres);
        test.Songs.AddRange(test.File("a"), test.File("b"));
        test.Embedder.Answers["a"] = [1, 0];
        test.Embedder.Answers["b"] = [1, 0.1f];
        await test.Listening.ListenToAllAsync(Cancel);

        test.Options.ModelPath = "other-model.pb";
        test.Embedder.Heard.Clear();

        Assert.Null(await test.Vectors.NearestAsync("a", 5, null, Cancel));
        await test.Listening.ListenToAllAsync(Cancel);
        Assert.Equal(["a", "b"], test.Embedder.Heard.Order());
        Assert.Single(await test.Vectors.NearestAsync("a", 5, null, Cancel) ?? []);
    }

    [Fact]
    public async Task NeighboursAreRankedByCosineLeaveOutTheSongAndKeepToThoseAmong()
    {
        await using var test = await Test.CreateAsync(postgres);
        await test.StoreAsync(("a", [1, 0]), ("b", [1, 0.2f]), ("c", [1, 1]), ("d", [0, 1]), ("e", [-1, 0]));

        var all = await test.Vectors.NearestAsync("a", 10, null, Cancel);
        var among = await test.Vectors.NearestAsync("a", 10, new HashSet<string> { "c", "d" }, Cancel);
        var few = await test.Vectors.NearestAsync("a", 2, null, Cancel);

        Assert.Equal(["b", "c", "d", "e"], all!.Select(found => found.SongId));
        Assert.Equal(0, all![^1].Similarity);
        Assert.Equal(["c", "d"], among!.Select(found => found.SongId));
        Assert.Equal(["b", "c"], few!.Select(found => found.SongId));
        Assert.Null(await test.Vectors.NearestAsync("none", 5, null, Cancel));
    }

    [Fact]
    public async Task APathRunsFromOneEndToTheOtherThroughTheSongsNearestEvenSteps()
    {
        await using var test = await Test.CreateAsync(postgres);
        await test.StoreAsync(
            ("start", [1, 0]), ("end", [0, 1]), ("near-start", [1, 0.1f]), ("middle", [1, 1]), ("near-end", [0.1f, 1]));

        var path = await test.Vectors.PathAsync("start", "end", 5, null, Cancel);

        Assert.Equal(["start", "near-start", "middle", "near-end", "end"], path!.Select(step => step.SongId));
        Assert.Equal(1, path![0].Similarity, 5);
        Assert.Equal(0, path![^1].Similarity, 5);
        Assert.Equal(["start", "end"], (await test.Vectors.PathAsync("start", "end", 2, null, Cancel))!.Select(step => step.SongId));
        Assert.Null(await test.Vectors.PathAsync("start", "none", 5, null, Cancel));
    }

    [Fact]
    public async Task APathFromASongToItselfIsThatSongOnce()
    {
        await using var test = await Test.CreateAsync(postgres);
        await test.StoreAsync(("a", [1, 0]), ("b", [0, 1]));

        var path = await test.Vectors.PathAsync("a", "a", 5, null, Cancel);

        var only = Assert.Single(path!);
        Assert.Equal("a", only.SongId);
        Assert.Equal(1, only.Similarity);
    }

    [Fact]
    public async Task ASongNearestTwoStepsStaysAtTheFirstSoThePathIsShorter()
    {
        await using var test = await Test.CreateAsync(postgres);
        await test.StoreAsync(("start", [1, 0]), ("end", [0, 1]), ("only", [1, 1]));

        var path = await test.Vectors.PathAsync("start", "end", 6, null, Cancel);

        Assert.Equal(["start", "only", "end"], path!.Select(step => step.SongId));
    }

    [Fact]
    public async Task TheMiddleOfSeveralSongsRanksAllSongsAndIsEmptyWhereNoneWasHeard()
    {
        await using var test = await Test.CreateAsync(postgres);
        await test.StoreAsync(("a", [1, 0]), ("b", [0, 1]), ("near", [1, 1]), ("far", [-1, -1]));

        var middle = await test.Vectors.NearestToMiddleAsync(["a", "b"], 3, null, false, Cancel);
        var within = await test.Vectors.NearestToMiddleAsync(["a", "b"], 3, new HashSet<string> { "far", "near" }, false, Cancel);
        var none = await test.Vectors.NearestToMiddleAsync(["unheard"], 3, null, false, Cancel);

        Assert.Equal("near", middle[0].SongId);
        Assert.Equal(["near", "far"], within.Select(found => found.SongId));
        Assert.Equal(0, within[1].Similarity);
        Assert.Empty(none);
        var others = await test.Vectors.NearestToMiddleAsync(["a", "b"], 3, null, true, Cancel);
        Assert.DoesNotContain(others, found => found.SongId is "a" or "b");
    }

    private sealed class FakeEmbedder : IEmbedder
    {
        public Dictionary<string, float[]> Answers { get; } = [];
        public HashSet<string> Unreadable { get; } = [];
        public List<string> Heard { get; } = [];
        public HashSet<string> Crashing { get; } = [];
        public bool Broken { get; set; }

        public Task<float[]?> EmbedAsync(string path, CancellationToken cancellationToken)
        {
            if (Broken)
            {
                throw new EmbedderUnavailableException("no model");
            }

            var name = Path.GetFileName(path);
            Heard.Add(name);
            if (Crashing.Contains(name))
            {
                throw new EmbedderCrashedException("crash");
            }

            return Unreadable.Contains(name)
                ? throw new UnreadableAudioException("broken")
                : Task.FromResult<float[]?>(Answers.GetValueOrDefault(name, [1, 1]));
        }
    }

    private sealed class FakeSongs(List<SongToHear> songs) : ISongsToHear
    {
        public Task<IReadOnlyList<SongToHear>> NextAsync(string? afterSongId, int count, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<SongToHear>>(songs
                .Where(song => afterSongId is null || string.CompareOrdinal(song.SongId, afterSongId) > 0)
                .OrderBy(song => song.SongId, StringComparer.Ordinal).Take(count).ToList());
    }

    private sealed class Test : IAsyncDisposable
    {
        private readonly ServiceProvider _services;

        private Test(ServiceProvider services, SimilarityOptions options, string folder, FakeEmbedder embedder, List<SongToHear> songs)
        {
            _services = services;
            Options = options;
            Folder = folder;
            Embedder = embedder;
            Songs = songs;
        }

        public SimilarityOptions Options { get; }
        public string Folder { get; }
        public FakeEmbedder Embedder { get; }
        public List<SongToHear> Songs { get; }

        public SonicListening Listening => (SonicListening)_services.GetRequiredService<ISonicListening>();
        public ISonicVectors Vectors => _services.GetRequiredService<ISonicVectors>();

        public static async Task<Test> CreateAsync(Postgres postgres)
        {
            var options = new SimilarityOptions { PythonPath = "python", ModelPath = "model.pb" };
            var embedder = new FakeEmbedder();
            var songs = new List<SongToHear>();
            var services = new ServiceCollection()
                .AddLogging()
                .AddSingleton<IEmbedder>(embedder)
                .AddSingleton<ISongsToHear>(new FakeSongs(songs))
                .AddSimilarity(options, postgres.NewDatabase())
                .BuildServiceProvider();
            await services.MigrateSimilarityAsync(Cancel);
            return new Test(services, options, Directory.CreateTempSubdirectory("fonoteca-similarity-").FullName, embedder, songs);
        }

        public SongToHear File(string name)
        {
            var path = Path.Combine(Folder, name);
            System.IO.File.WriteAllText(path, "");
            return new SongToHear(name, path);
        }

        public SimilarityDbContext Context() =>
            _services.GetRequiredService<IDbContextFactory<SimilarityDbContext>>().CreateDbContext();

        public async Task StoreAsync(params (string Id, float[] Values)[] vectors)
        {
            using var context = Context();
            foreach (var (id, values) in vectors)
            {
                context.Vectors.Add(new VectorRow
                {
                    SongId = id,
                    Model = Options.Model,
                    Values = Fonoteca.Similarity.Vectors.Normalised(values),
                    HeardAt = DateTimeOffset.UnixEpoch,
                });
            }

            await context.SaveChangesAsync(Cancel);
        }

        public async ValueTask DisposeAsync()
        {
            await _services.DisposeAsync();
            Directory.Delete(Folder, recursive: true);
        }
    }
}
