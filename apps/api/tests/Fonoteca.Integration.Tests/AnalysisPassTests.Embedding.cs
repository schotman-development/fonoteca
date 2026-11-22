using System.Globalization;
using System.Net.Http.Json;
using Fonoteca.Api.Endpoints;
using Fonoteca.Domain.Abstractions;
using Fonoteca.Domain.Catalogue;
using Fonoteca.Fixtures;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Fonoteca.Integration.Tests;

/// <summary>
/// The analysis pass's third question, the sonic embedding, with the tools
/// faked so what is pinned is the pass's bookkeeping: which half is pending,
/// which stamp goes on, and what a tool's fault does.
/// </summary>
[Collection(nameof(PostgresCollection))]
public sealed class AnalysisPassEmbeddingTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset Measured = DateTimeOffset.Parse("2026-02-02T00:00:00Z", CultureInfo.InvariantCulture);

    private string _connectionString = string.Empty;
    private string _root = string.Empty;
    private WebApplicationFactory<Program>? _factory;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _connectionString = await postgres.CreateDatabaseAsync(Token).ConfigureAwait(false);
        _root = Directory.CreateTempSubdirectory("fonoteca-analysis-embedding-").FullName;

        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.SignedIn();
            builder.UseSetting("ConnectionStrings:Fonoteca", _connectionString);
            builder.UseSetting("Fonoteca:LibraryPath", _root);
            builder.UseSetting("Fonoteca:WarmCandidates", "false");
            builder.UseSetting("Fonoteca:IdentifyAfterScan", "false");
            builder.UseSetting("Fonoteca:MusicBrainzContact", string.Empty);
        });

        using var warm = _factory.CreateClient();
    }

    public async ValueTask DisposeAsync()
    {
        if (_factory is not null) await _factory.DisposeAsync().ConfigureAwait(false);

        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    private const string Python = "/usr/bin/python3";
    private const string Model = "/models/discogs-effnet-bs64-1.pb";

    /// <summary>A file gets its vector, the model's name and the stamp, each half from its own tool.</summary>
    [Fact]
    public async Task AFileGetsItsEmbeddingTheModelAndTheStamp()
    {
        var file = await SeedFileAsync("a.flac");
        var embedder = new FakeEmbedder();

        var status = await RunAsync(Configure(embedder, Python, Model));

        Assert.Equal(1, status.LastCompleted!.Measured);
        Assert.Equal(["a.flac"], embedder.Asked);

        var row = await ReadAsync(file);
        Assert.NotNull(row.Embedding);
        Assert.Equal([0.5f, 0.25f], row.Embedding);
        Assert.Equal("discogs-effnet-bs64-1", row.EmbeddingModel);
        Assert.NotNull(row.EmbeddingMeasuredUtc);
        Assert.NotNull(row.TempoAndKeyMeasuredUtc);
    }

    /// <summary>Turning the model on asks the embedding alone of a file the other tools settled.</summary>
    [Fact]
    public async Task AFileSettledByTheOtherToolsIsAskedOnlyForItsEmbedding()
    {
        var file = await SeedFileAsync("a.flac", measured: true, tempo: true);
        var embedder = new FakeEmbedder();

        await RunAsync(Configure(embedder, Python, Model));

        Assert.Equal(["a.flac"], embedder.Asked);

        var row = await ReadAsync(file);
        Assert.Equal(-9, row.Measurement!.IntegratedLufs);
        Assert.Equal(90, row.TempoAndKey!.Bpm);
        Assert.Equal(Measured, row.TempoAndKeyMeasuredUtc);
        Assert.NotNull(row.Embedding);
    }

    /// <summary>A file waiting only for its embedding is pending, or the button would say there is nothing to do.</summary>
    [Fact]
    public async Task AFileWaitingOnlyForItsEmbeddingIsPending()
    {
        await SeedFileAsync("a.flac", measured: true, tempo: true);

        await using var factory = Configure(new FakeEmbedder(), Python, Model);
        using var client = factory.CreateClient();

        var status = await client.GetFromJsonAsync<AnalysisStatusResponse>(
            new Uri("/api/library/analyse", UriKind.Relative), Token);

        Assert.Equal(1, status!.Coverage.Pending);
    }

    /// <summary>With the model unset, or no interpreter to run it, nothing is asked and nothing is pending.</summary>
    [Theory]
    [InlineData(Python, "")]
    [InlineData("", Model)]
    public async Task WithTheModelOrThePythonMissingTheEmbeddingIsNeverAsked(string python, string model)
    {
        var file = await SeedFileAsync("a.flac", measured: true, tempo: true);
        var embedder = new FakeEmbedder();

        var status = await RunAsync(Configure(embedder, python, model));

        Assert.Empty(embedder.Asked);
        Assert.Equal(0, status.Coverage.Pending);

        var row = await ReadAsync(file);
        Assert.Null(row.Embedding);
        Assert.Null(row.EmbeddingMeasuredUtc);
    }

    /// <summary>A file the model could not listen to is stamped with no vector, so it is not asked again.</summary>
    [Fact]
    public async Task AFileTheModelCouldNotListenToIsStampedWithNoVector()
    {
        var file = await SeedFileAsync("a.flac", measured: true, tempo: true);

        var status = await RunAsync(Configure(new FakeEmbedder { Vector = null }, Python, Model));

        Assert.Equal(1, status.LastCompleted!.Unmeasurable);

        var row = await ReadAsync(file);
        Assert.Null(row.Embedding);
        Assert.Null(row.EmbeddingModel);
        Assert.NotNull(row.EmbeddingMeasuredUtc);
    }

    /// <summary>A file that would not decode marks one row as failed, leaves it unstamped and does not end the pass.</summary>
    [Fact]
    public async Task AFileThatWillNotDecodeIsStampedAndDoesNotEndThePass()
    {
        var file = await SeedFileAsync("a.flac", measured: true, tempo: true);

        var status = await RunAsync(Configure(new FakeEmbedder { Throws = true, FileFault = true }, Python, Model));

        Assert.Null(status.LastError);
        Assert.NotNull(status.LastCompleted);

        var row = await ReadAsync(file);
        Assert.Null(row.Embedding);
        Assert.NotNull(row.EmbeddingMeasuredUtc);
    }

    /// <summary>A model that cannot run is the tool's fault: the pass ends and the file carries no stamp.</summary>
    [Fact]
    public async Task AModelThatCannotRunEndsThePassAndStampsNothing()
    {
        var file = await SeedFileAsync("a.flac", measured: true, tempo: true);

        var status = await RunAsync(Configure(new FakeEmbedder { Throws = true, FileFault = false }, Python, Model));

        Assert.NotNull(status.LastError);
        Assert.Null(status.LastCompleted);

        var row = await ReadAsync(file);
        Assert.Null(row.EmbeddingMeasuredUtc);
        Assert.Null(row.Embedding);
    }

    /// <summary>A scan that sees the audio change forgets the vector, its model and its stamp.</summary>
    [Fact]
    public async Task AScanThatSeesTheBytesChangeForgetsTheEmbedding()
    {
        var file = await SeedFileAsync("a.mp3", measured: true, tempo: true, embedded: true);

        using var client = _factory!.CreateClient();
        (await client.PostAsync(new Uri("/api/library/scan", UriKind.Relative), null, Token)).EnsureSuccessStatusCode();

        var row = await ReadAsync(file);
        Assert.Null(row.Embedding);
        Assert.Null(row.EmbeddingModel);
        Assert.Null(row.EmbeddingMeasuredUtc);
    }

    private WebApplicationFactory<Program> Configure(FakeEmbedder embedder, string python, string model) =>
        _factory!.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Fonoteca:EssentiaPythonPath", python);
            builder.UseSetting("Fonoteca:EmbeddingModelPath", model);
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<IAudioMeasurer>(new FakeMeasurer());
                services.AddSingleton<ITempoAndKeyMeasurer>(new FakeEssentia());
                services.AddSingleton<IEmbeddingMeasurer>(embedder);
            });
        });

    private async Task<MediaFile> ReadAsync(MediaFileId id)
    {
        var db = PostgresFixture.CreateContext(_connectionString);
        await using (db.ConfigureAwait(false))
        {
            return await db.MediaFiles.AsNoTracking().SingleAsync(f => f.Id == id, Token).ConfigureAwait(false);
        }
    }

    private async Task<MediaFileId> SeedFileAsync(string path, bool measured = false, bool tempo = false, bool embedded = false)
    {
        var db = PostgresFixture.CreateContext(_connectionString);
        await using (db.ConfigureAwait(false))
        {
            // A scan reads the seeded size of 1 as a change; the analyse pass needs only that the file is there.
            await File.WriteAllBytesAsync(Path.Combine(_root, path), [1, 2, 3, 4], Token).ConfigureAwait(false);

            var id = MediaFileId.New();
            db.MediaFiles.Add(new MediaFile
            {
                Id = id,
                Path = path,
                SizeBytes = 1,
                LastModifiedUtc = DateTimeOffset.Parse("2026-01-01T00:00:00Z", CultureInfo.InvariantCulture),
                MeasuredUtc = measured ? Measured : null,
                Measurement = measured ? new AudioMeasurement { IntegratedLufs = -9 } : null,
                Waveform = measured ? [0.25f] : null,
                TempoAndKeyMeasuredUtc = tempo ? Measured : null,
                TempoAndKey = tempo ? new TempoAndKey { Bpm = 90, BpmConfidence = 2, Key = "C", Scale = "major", KeyStrength = 0.5 } : null,
                EmbeddingMeasuredUtc = embedded ? Measured : null,
                Embedding = embedded ? [1f] : null,
                EmbeddingModel = embedded ? "old" : null,
            });

            await db.SaveChangesAsync(Token).ConfigureAwait(false);
            return id;
        }
    }

    private static async Task<AnalysisStatusResponse> RunAsync(WebApplicationFactory<Program> factory)
    {
        await using (factory.ConfigureAwait(false))
        {
            using var client = factory.CreateClient();

            (await client.PostAsync(new Uri("/api/library/analyse", UriKind.Relative), null, Token).ConfigureAwait(false)).EnsureSuccessStatusCode();

            for (var attempt = 0; attempt < 1200; attempt++)
            {
                var status = await client.GetFromJsonAsync<AnalysisStatusResponse>(
                    new Uri("/api/library/analyse", UriKind.Relative), Token).ConfigureAwait(false);

                if (status is { Running: false } && (status.LastCompleted is not null || status.LastError is not null)) return status;

                await Task.Delay(50, Token).ConfigureAwait(false);
            }
        }

        throw new InvalidOperationException("The analysis pass did not finish.");
    }

    private sealed class FakeMeasurer : IAudioMeasurer
    {
        public List<string> Asked { get; } = [];

        public Task<MeasuredAudio?> MeasureAsync(LibraryPath path, CancellationToken cancellationToken = default)
        {
            lock (Asked) Asked.Add(path.Value);
            return Task.FromResult<MeasuredAudio?>(new MeasuredAudio(new AudioMeasurement { IntegratedLufs = -14 }, [0.5f]));
        }
    }

    private sealed class FakeEssentia : ITempoAndKeyMeasurer
    {
        public Task<TempoAndKey?> MeasureAsync(LibraryPath path, CancellationToken cancellationToken = default) =>
            Task.FromResult<TempoAndKey?>(new TempoAndKey { Bpm = 120, BpmConfidence = 3, Key = "A", Scale = "minor", KeyStrength = 0.8 });
    }

    private sealed class FakeEmbedder : IEmbeddingMeasurer
    {
        public List<string> Asked { get; } = [];

        public float[]? Vector { get; init; } = [0.5f, 0.25f];

        public bool Throws { get; init; }

        public bool FileFault { get; init; }

        public Task<float[]?> MeasureAsync(LibraryPath path, CancellationToken cancellationToken = default)
        {
            lock (Asked) Asked.Add(path.Value);

            if (Throws) throw new AudioProbeFailedException(path, "the model would not run", FileFault);

            return Task.FromResult(Vector);
        }
    }
}
