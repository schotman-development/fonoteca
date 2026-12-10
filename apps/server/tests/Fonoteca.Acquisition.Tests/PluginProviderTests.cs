using Fonoteca.Acquisition.Download;
using Fonoteca.Sdk.Downloads;

namespace Fonoteca.Acquisition.Tests;

public sealed class PluginProviderTests(Postgres postgres)
{
    internal sealed class InProcess : IDownloadProvider
    {
        public string StartedId { get; init; } = "d1";

        public OfferedAlbum? Album { get; set; }

        public Task<ProviderInfo> GetInfoAsync(CancellationToken cancellationToken) =>
            Task.FromResult(new ProviderInfo("ignored", "In process", "1", false, true, true));

        public Task<IReadOnlyList<OfferedAlbumSummary>> SearchAsync(string query, int limit, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<OfferedAlbumSummary>>([new OfferedAlbumSummary("p1", query, "Nobody", null, 1, null, new OfferedQuality(true))]);

        public Task<OfferedAlbum?> FindAlbumAsync(string albumId, CancellationToken cancellationToken) => Task.FromResult(Album);

        public Task<string> StartAsync(string albumId, IReadOnlyList<string>? trackIds, CancellationToken cancellationToken) => Task.FromResult(StartedId);

        public Task<PreparationStatus> GetStatusAsync(string downloadId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<long> FetchTrackAsync(string downloadId, string trackId, string destination, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task ForgetAsync(string downloadId, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    [Fact]
    public async Task AProviderAPluginAddedIsListedAndSearchedUnderThePluginsId()
    {
        await using var harness = await Harness.CreateAsync(postgres, plugins: new NamedDownloadProvider("in-process", new InProcess()));
        var cancellation = TestContext.Current.CancellationToken;

        var listed = await harness.Downloads.GetProvidersAsync(cancellation);

        Assert.Equal(["in-process", "qobuz"], listed.Select(provider => provider.Id));
        Assert.Equal("Abbey", (await harness.Downloads.SearchAsync("in-process", "Abbey", cancellation))!.Single().Title);
    }

    [Fact]
    public async Task APluginProviderWithTheIdOfAConfiguredOneIsLeftOutAndSaidAndTheRestWorks()
    {
        await using var harness = await Harness.CreateAsync(postgres, plugins: new NamedDownloadProvider("qobuz", new InProcess()));

        var listed = await harness.Downloads.GetProvidersAsync(TestContext.Current.CancellationToken);

        Assert.Equal(2, listed.Count);
        Assert.Contains(listed, provider => provider is { Id: "qobuz", Name: "Qobuz" });
        Assert.Contains(listed, provider => provider is { Id: "qobuz", CanDownload: false, Problem: "Another provider has the id 'qobuz'" });
        Assert.Equal("Abbey Road", (await harness.Downloads.SearchAsync("qobuz", "abbey", TestContext.Current.CancellationToken))!.Single().Title);
    }

    [Fact]
    public async Task ADownloadIdThatCollapsesAUrlFailsTheDownload()
    {
        var plugin = new InProcess { StartedId = "..", Album = Albums1.Abbey with { Id = "p1" } };
        await using var harness = await Harness.CreateAsync(postgres, plugins: new NamedDownloadProvider("in-process", plugin));

        var started = await harness.Downloads.StartAsync("in-process", "p1", null, TestContext.Current.CancellationToken);
        harness.StartWorker();
        var job = await harness.WaitForAsync(started.Job!.Id, DownloadState.Failed);

        Assert.Equal("The provider answered a download without a usable id", job.Message);
    }
}
