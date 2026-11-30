using Fonoteca.Download.Contract;

namespace Fonoteca.Provider.Torrent.Tests;

public sealed class TorrentDownloadsTests : IDisposable
{
    private const string Hash = "c5e293eaff363f71c3ee0d2ffd55e7f40a390240";

    private readonly string root = Path.Combine(Path.GetTempPath(), "fonoteca-torrent-tests-" + Guid.NewGuid().ToString("N"));
    private readonly FakeIndexer indexer = new();
    private readonly FakeClient client = new();

    public TorrentDownloadsTests()
    {
        Directory.CreateDirectory(Path.Combine(root, "downloads"));
    }

    public void Dispose() => Directory.Delete(root, recursive: true);

    private TorrentSettings Settings() => new()
    {
        DownloadsPath = Path.Combine(root, "downloads"),
        StatePath = Path.Combine(root, "state"),
    };

    private (TorrentCatalogue Catalogue, TorrentDownloads Downloads) Build()
    {
        var settings = Settings();
        var catalogue = new TorrentCatalogue(indexer, client, settings, new Microsoft.Extensions.Caching.Memory.MemoryCache(new Microsoft.Extensions.Caching.Memory.MemoryCacheOptions()));

        return (catalogue, new TorrentDownloads(catalogue, client, settings));
    }

    private void PutTracksOnDisk(int size = 5)
    {
        Directory.CreateDirectory(Path.Combine(root, "downloads", "Kind of Blue"));

        foreach (var name in new[] { "01 So What.flac", "02 Blue in Green.flac" })
        {
            File.WriteAllBytes(Path.Combine(root, "downloads", "Kind of Blue", name), new byte[size]);
        }
    }

    private async Task<(TorrentDownloads Downloads, string Id)> Started(IReadOnlyList<string>? trackIds = null)
    {
        var (catalogue, downloads) = Build();

        await catalogue.SearchAsync("kind of blue", 10, CancellationToken.None);

        return (downloads, (await downloads.StartAsync(new StartDownloadBody(Hash, trackIds), CancellationToken.None))!);
    }

    [Fact]
    public async Task SearchReturnsAlbumsNamedByTheirReleaseAndKeyedByInfoHash()
    {
        var (catalogue, _) = Build();

        var found = Assert.Single(await catalogue.SearchAsync("kind of blue", 10, CancellationToken.None));

        Assert.Equal(Hash, found.Id);
        Assert.Equal("Kind of Blue", found.Title);
        Assert.Equal("Miles Davis", found.Artist);
        Assert.True(found.Quality.Lossless);
        Assert.Null(found.CoverUrl);
    }

    [Fact]
    public async Task AnAlbumTakesItsTracksFromTheTorrentFile()
    {
        var (catalogue, _) = Build();

        await catalogue.SearchAsync("kind of blue", 10, CancellationToken.None);
        var album = await catalogue.AlbumAsync(Hash, CancellationToken.None);

        Assert.Equal(2, album!.TrackCount);
        Assert.Equal(["So What", "Blue in Green"], album.Tracks.Select(track => track.Title));
    }

    [Fact]
    public async Task AnIdNobodySearchedForIsNotOnOffer()
    {
        var (catalogue, downloads) = Build();

        Assert.Null(await catalogue.AlbumAsync(Hash, CancellationToken.None));
        Assert.Null(await downloads.StartAsync(new StartDownloadBody(Hash), CancellationToken.None));
        Assert.Empty(client.Added);
    }

    [Fact]
    public async Task StartingAddsTheTorrentUnderATagAndKeepsNothingInMemory()
    {
        var (downloads, id) = await Started();

        Assert.Equal("fonoteca-" + id, Assert.Single(client.Added));

        // A new instance, as after a restart, still knows the download.
        var (_, restarted) = Build();

        Assert.NotNull(await restarted.StatusAsync(id, CancellationToken.None));
        Assert.NotNull(downloads);
    }

    [Fact]
    public async Task AnIncompleteTorrentIsPreparingWithItsProgress()
    {
        var (downloads, id) = await Started();

        client.State = new TorrentState(Hash, 0.4, "downloading", Failed: false);

        var status = await downloads.StatusAsync(id, CancellationToken.None);

        Assert.Equal(DownloadStates.Preparing, status!.State);
        Assert.Equal(0.4, status.Progress);
        Assert.Empty(status.Tracks);
    }

    [Fact]
    public async Task ABrokenTorrentFailsAndOneTheClientLostFailsToo()
    {
        var (downloads, id) = await Started();

        client.State = new TorrentState(Hash, 0.4, "error", Failed: true);
        Assert.Equal(DownloadStates.Failed, (await downloads.StatusAsync(id, CancellationToken.None))!.State);

        client.State = null;
        Assert.Equal(DownloadStates.Failed, (await downloads.StatusAsync(id, CancellationToken.None))!.State);
    }

    [Fact]
    public async Task ACompleteTorrentIsReadyWithEveryAudioFileAndNothingElse()
    {
        var (downloads, id) = await Started();
        PutTracksOnDisk();

        client.State = new TorrentState(Hash, 1, "stalledUP", Failed: false);

        var status = await downloads.StatusAsync(id, CancellationToken.None);

        Assert.Equal(DownloadStates.Ready, status!.State);
        Assert.Equal(["t0", "t1"], status.Tracks.Select(track => track.Id));
        Assert.All(status.Tracks, track => Assert.Equal("flac", track.Extension));
    }

    [Fact]
    public async Task OnlyTheAskedForTracksAreReportedAndAMissingOneIsSkipped()
    {
        var (downloads, id) = await Started(["t1", "t9", "t1"]);
        PutTracksOnDisk();

        client.State = new TorrentState(Hash, 1, "stalledUP", Failed: false);

        var status = await downloads.StatusAsync(id, CancellationToken.None);

        Assert.Equal([(TrackStates.Ready, "t1"), (TrackStates.Skipped, "t9")], status!.Tracks.Select(track => (track.State, track.Id)));
    }

    [Fact]
    public async Task ForgettingSomethingThatIsNotTheStateFileDoesNotFail()
    {
        var (_, downloads) = Build();
        var id = Guid.NewGuid().ToString("N");
        Directory.CreateDirectory(Path.Combine(root, "state", id + ".json"));

        await downloads.ForgetAsync(id, CancellationToken.None);

        Assert.True(Directory.Exists(Path.Combine(root, "state", id + ".json")));
    }

    [Fact]
    public async Task AnEmptyAskMeansEveryTrack()
    {
        var (downloads, id) = await Started([]);
        PutTracksOnDisk();

        client.State = new TorrentState(Hash, 1, "stalledUP", Failed: false);

        Assert.Equal(["t0", "t1"], (await downloads.StatusAsync(id, CancellationToken.None))!.Tracks.Select(track => track.Id));
    }

    [Fact]
    public async Task AFileThatIsNotTheSizeTheClientReportsIsNeitherListedReadyNorServed()
    {
        var (downloads, id) = await Started();
        PutTracksOnDisk(size: 9);

        client.State = new TorrentState(Hash, 1, "stalledUP", Failed: false);

        var status = await downloads.StatusAsync(id, CancellationToken.None);

        Assert.Equal(DownloadStates.Failed, status!.State);
        Assert.All(status.Tracks, track => Assert.Equal(TrackStates.Failed, track.State));
        Assert.Null(await downloads.TrackAsync(id, "t0", CancellationToken.None));
    }

    [Theory]
    [InlineData("moving")]
    [InlineData("downloading")]
    public async Task AFullTorrentStillCheckingOrMovingIsNotComplete(string state)
    {
        var (downloads, id) = await Started();
        PutTracksOnDisk();

        client.State = new TorrentState(Hash, 1, state, Failed: false);

        Assert.Equal(DownloadStates.Preparing, (await downloads.StatusAsync(id, CancellationToken.None))!.State);
    }

    [Fact]
    public async Task ATrackIsServedFromTheDownloadsDirectoryOnlyOnceComplete()
    {
        var (downloads, id) = await Started();

        Directory.CreateDirectory(Path.Combine(root, "downloads", "Kind of Blue"));
        await File.WriteAllTextAsync(Path.Combine(root, "downloads", "Kind of Blue", "01 So What.flac"), "audio");

        client.State = new TorrentState(Hash, 0.5, "downloading", Failed: false);
        Assert.Null(await downloads.TrackAsync(id, "t0", CancellationToken.None));

        client.State = new TorrentState(Hash, 1, "stalledUP", Failed: false);
        Assert.Equal("01 So What.flac", (await downloads.TrackAsync(id, "t0", CancellationToken.None))!.Name);
        Assert.Null(await downloads.TrackAsync(id, "t1", CancellationToken.None));
    }

    [Fact]
    public async Task ForgettingTakesTheTagOffAndLeavesTheTorrentAlone()
    {
        var (downloads, id) = await Started();

        await downloads.ForgetAsync(id, CancellationToken.None);

        Assert.Equal(["fonoteca-" + id], client.Untagged);
        Assert.Null(await downloads.StatusAsync(id, CancellationToken.None));

        await downloads.ForgetAsync(id, CancellationToken.None);
        await downloads.ForgetAsync("../x", CancellationToken.None);
    }

    [Fact]
    public async Task AClientThatCannotBeReachedRefusesAStart()
    {
        var (catalogue, downloads) = Build();

        await catalogue.SearchAsync("kind of blue", 10, CancellationToken.None);
        client.Problem = "qBittorrent cannot be reached.";

        await Assert.ThrowsAsync<TorrentUnavailableException>(() => downloads.StartAsync(new StartDownloadBody(Hash), CancellationToken.None));
    }

    [Fact]
    public void AStateFileThatIsNotOursIsNoDownload()
    {
        var (_, downloads) = Build();
        var id = Guid.NewGuid().ToString("N");

        Directory.CreateDirectory(Path.Combine(root, "state"));
        File.WriteAllText(Path.Combine(root, "state", id + ".json"), """{"albumId":"../../x","title":"t"}""");

        Assert.Null(downloads.StatusAsync(id, CancellationToken.None).Result);
    }

    [Fact]
    public void AFileOutsideTheDownloadsDirectoryOrBehindALinkIsNotServed()
    {
        var downloads = Path.Combine(root, "downloads");
        var outside = Path.Combine(root, "outside");

        Directory.CreateDirectory(outside);
        File.WriteAllText(Path.Combine(outside, "secret.flac"), "x");
        File.WriteAllText(Path.Combine(downloads, "real.flac"), "x");
        Directory.CreateSymbolicLink(Path.Combine(downloads, "linked"), outside);
        File.CreateSymbolicLink(Path.Combine(downloads, "link.flac"), Path.Combine(outside, "secret.flac"));

        Assert.NotNull(TorrentDownloads.PlainFileUnder(downloads, "real.flac"));
        Assert.Null(TorrentDownloads.PlainFileUnder(downloads, "../outside/secret.flac"));
        Assert.Null(TorrentDownloads.PlainFileUnder(downloads, "linked/secret.flac"));
        Assert.Null(TorrentDownloads.PlainFileUnder(downloads, "link.flac"));
        Assert.Null(TorrentDownloads.PlainFileUnder(downloads, "missing.flac"));
        Assert.Null(TorrentDownloads.PlainFileUnder(downloads, "/etc/passwd"));
    }

    private sealed class FakeIndexer : ITorrentIndexer
    {
        public Task<IReadOnlyList<TorrentResult>> SearchAsync(string query, int limit, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<TorrentResult>>([new TorrentResult(Hash, "Miles Davis - Kind of Blue (1959) [FLAC]", 300, 12, "magnet:?xt=urn:btih:" + Hash, "http://prowlarr/dl?apikey=SECRET")]);

        public Task<byte[]?> TorrentFileAsync(TorrentResult result, CancellationToken cancellationToken) =>
            Task.FromResult<byte[]?>(System.Text.Encoding.UTF8.GetBytes(
                "d4:infod5:filesld6:lengthi5e4:pathl15:01 So What.flaceed6:lengthi5e4:pathl21:02 Blue in Green.flaceed6:lengthi5e4:pathl9:cover.jpgeee4:name12:Kind of Blueee"));

        public Task<string?> ProblemAsync(CancellationToken cancellationToken) => Task.FromResult<string?>(null);
    }

    private sealed class FakeClient : ITorrentClient
    {
        public List<string> Added { get; } = [];

        public List<string> Untagged { get; } = [];

        public TorrentState? State { get; set; } = new(Hash, 0, "metaDL", Failed: false);

        public string? Problem { get; set; }

        public Task AddAsync(TorrentResult result, byte[]? torrentFile, string tag, CancellationToken cancellationToken)
        {
            Added.Add(tag);

            return Task.CompletedTask;
        }

        public Task<TorrentState?> FindAsync(string tag, CancellationToken cancellationToken) =>
            Task.FromResult(Added.Contains(tag) && !Untagged.Contains(tag) ? State : null);

        public Task<IReadOnlyList<TorrentFile>> FilesAsync(string hash, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<TorrentFile>>([
                new("Kind of Blue/01 So What.flac", 5), new("Kind of Blue/02 Blue in Green.flac", 5), new("Kind of Blue/cover.jpg", 5)]);

        public Task UntagAsync(string hash, string tag, CancellationToken cancellationToken)
        {
            Untagged.Add(tag);

            return Task.CompletedTask;
        }

        public Task<string?> ProblemAsync(CancellationToken cancellationToken) => Task.FromResult(Problem);
    }
}
