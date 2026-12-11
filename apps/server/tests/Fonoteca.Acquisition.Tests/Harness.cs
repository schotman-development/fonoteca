using Fonoteca.Acquisition.Download;
using Fonoteca.Acquisition.Follow;
using Fonoteca.Acquisition.Upgrade;
using Fonoteca.Acquisition.Wanted;
using Fonoteca.Kernel.Events;
using Fonoteca.Kernel.Facts;
using Fonoteca.Sdk.Downloads;
using Microsoft.Extensions.DependencyInjection;

namespace Fonoteca.Acquisition.Tests;

internal sealed class ManualTime : TimeProvider
{
    private DateTimeOffset now = new(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => now;

    public void Advance(TimeSpan by) => now += by;
}

internal sealed class StandInRoots(string path) : IMusicRoots
{
    public IReadOnlyList<RootFolder> Roots { get; } = [new RootFolder(1, path)];
}

internal sealed class StandInHeld : IHeldAlbums
{
    public List<string> Answer { get; } = [];

    /// <summary>Runs while the library is asked, which is after the last track is fetched.</summary>
    public Func<Task>? WhileAsked { get; set; }

    public async Task<IReadOnlyList<string>> FindAsync(string artist, string title, CancellationToken cancellationToken)
    {
        if (WhileAsked is not null)
        {
            await WhileAsked();
        }

        return [.. Answer];
    }
}

/// <summary>The library's measured albums, as tests set them.</summary>
internal sealed class StandInQuality : IHeldQuality
{
    public Dictionary<string, HeldAlbum> Albums { get; } = [];
    public Dictionary<string, List<HeldSong>> Songs { get; } = [];
    public Dictionary<(int RootId, string Folder), string> Folders { get; } = [];

    public Task<IReadOnlyList<string>> GetAlbumIdsBelowHiResAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<string>>([.. Albums.Values.Where(album => album.Tier < HeldTier.HiRes).Select(album => album.AlbumId).Order()]);

    public Task<IReadOnlyList<HeldAlbum>> FindAsync(IReadOnlyCollection<string> albumIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<HeldAlbum>>([.. albumIds.Where(Albums.ContainsKey).Select(id => Albums[id])]);

    public Task<IReadOnlyList<HeldSong>> GetSongsAsync(string albumId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<HeldSong>>([.. Songs.GetValueOrDefault(albumId) ?? []]);

    public Task<string?> FindAlbumIdInFolderAsync(int rootId, string folder, CancellationToken cancellationToken) =>
        Task.FromResult(Folders.GetValueOrDefault((rootId, folder)));
}

internal sealed class StandInSystem : ISystemFacts
{
    public bool FileWritesAllowed { get; set; } = true;

    public Task<SystemFacts> GetAsync(CancellationToken cancellationToken) => Task.FromResult(new SystemFacts(FileWritesAllowed, []));
}

internal sealed class StandInEvents : IEventLog
{
    public List<NewEvent> Told { get; } = [];

    public Task AppendAsync(NewEvent newEvent, CancellationToken cancellationToken)
    {
        Told.Add(newEvent);
        return Task.CompletedTask;
    }
}

internal sealed class StandInFiled : IMusicFiled
{
    public int Times { get; private set; }

    public bool Fails { get; set; }

    public Task FiledAsync(CancellationToken cancellationToken)
    {
        Times++;
        if (Fails)
        {
            throw new InvalidOperationException("The library could not be told");
        }

        return Task.CompletedTask;
    }
}

/// <summary>The module over a database of its own, a provider in memory, and folders in the temporary one.</summary>
internal sealed class Harness : IAsyncDisposable
{
    private readonly ServiceProvider services;
    private readonly string folder = Path.Combine(Path.GetTempPath(), "acq-" + Guid.NewGuid().ToString("N"));
    private CancellationTokenSource? running;
    private Task? run;

    private Harness(Postgres postgres, Action<AcquisitionOptions>? configure, bool inboxInRoot = false, params NamedDownloadProvider[] plugins)
    {
        Root = Path.Combine(folder, "music");
        Inbox = Path.Combine(folder, "inbox");
        Directory.CreateDirectory(Root);
        var options = new AcquisitionOptions
        {
            InboxPath = Inbox,
            PollInterval = TimeSpan.FromMilliseconds(10),
            ReplacedPath = Path.Combine(folder, "replaced"),
        };
        options.Providers["qobuz"] = new ProviderOptions { Url = "http://provider.test", Token = FakeProvider.Token };
        options.InboxPath = inboxInRoot ? Path.Combine(Root, "inbox") : options.InboxPath;
        configure?.Invoke(options);
        services = new ServiceCollection()
            .AddSingleton<HttpMessageHandler>(Provider)
            .AddSingleton<TimeProvider>(Time)
            .AddSingleton<IMusicRoots>(new StandInRoots(Root))
            .AddSingleton<IHeldAlbums>(Held)
            .AddSingleton<IHeldQuality>(Quality)
            .AddSingleton<ISystemFacts>(Writes)
            .AddSingleton<IMusicFiled>(Filed)
            .AddSingleton<IEventLog>(Events)
            .AddSingleton<IEnumerable<NamedDownloadProvider>>(plugins)
            .AddAcquisition(options, postgres.NewDatabase())
            .BuildServiceProvider();
    }

    public FakeProvider Provider { get; } = new();
    public ManualTime Time { get; } = new();
    public StandInHeld Held { get; } = new();
    public StandInQuality Quality { get; } = new();
    public StandInSystem Writes { get; } = new();
    public StandInFiled Filed { get; } = new();
    public StandInEvents Events { get; } = new();
    public string Root { get; }
    public string Inbox { get; }
    public string Replaced => Path.Combine(folder, "replaced");
    public IDownloads Downloads => services.GetRequiredService<IDownloads>();
    public IFollows Follows => services.GetRequiredService<IFollows>();
    public IWanted Wanted => services.GetRequiredService<IWanted>();

    public static async Task<Harness> CreateAsync(Postgres postgres, Action<AcquisitionOptions>? configure = null, bool inboxInRoot = false, params NamedDownloadProvider[] plugins)
    {
        var harness = new Harness(postgres, configure, inboxInRoot, plugins);
        await harness.services.MigrateAcquisitionAsync();
        return harness;
    }

    public void StartWorker()
    {
        running = new CancellationTokenSource();
        run = services.GetRequiredService<IDownloadRun>().RunAsync(running.Token);
    }

    /// <summary>The worker's end, as the exception it stopped with.</summary>
    public async Task<Exception?> WorkerEndAsync()
    {
        try
        {
            await run!.WaitAsync(TimeSpan.FromSeconds(20));
            return null;
        }
        catch (Exception ended)
        {
            return ended;
        }
    }

    public async Task StopWorkerAsync()
    {
        await running!.CancelAsync();
        try
        {
            await run!;
        }
        catch (OperationCanceledException)
        {
            // Told to stop: that is how it ends.
        }
    }

    public async Task<DownloadJob> StartAndFinishAsync(string albumId = "al-1", params DownloadState[] until)
    {
        var started = await Downloads.StartAsync("qobuz", albumId, null, TestContext.Current.CancellationToken);
        Assert.Equal(StartOutcome.Started, started.Outcome);
        StartWorker();
        return await WaitForAsync(started.Job!.Id, until.Length == 0 ? [DownloadState.Done, DownloadState.Failed, DownloadState.AwaitingAnswer, DownloadState.Cancelled] : until);
    }

    public async Task<DownloadJob> WaitForAsync(Guid id, params DownloadState[] states)
    {
        var deadline = DateTime.UtcNow.AddSeconds(20);
        while (DateTime.UtcNow < deadline)
        {
            var job = await Downloads.FindAsync(id, TestContext.Current.CancellationToken);
            if (job is not null && states.Contains(job.State))
            {
                return job;
            }

            await Task.Delay(20, TestContext.Current.CancellationToken);
        }

        throw new TimeoutException($"The download did not reach {string.Join(" or ", states)}: {(await Downloads.FindAsync(id, TestContext.Current.CancellationToken))?.State}");
    }

    public string[] FilesInRoot() =>
        [.. Directory.EnumerateFiles(Root, "*", SearchOption.AllDirectories).Select(file => Path.GetRelativePath(Root, file)).Order()];

    public bool InboxIsEmpty() => !Directory.Exists(Inbox) || !Directory.EnumerateFileSystemEntries(Inbox).Any();

    public async ValueTask DisposeAsync()
    {
        if (running is not null)
        {
            await running.CancelAsync();
            try
            {
                await run!;
            }
            catch (OperationCanceledException)
            {
                // The worker was told to stop; that is how it ends.
            }
            catch (InvalidOperationException)
            {
                // A test of a bad configuration made it end before it was told to.
            }
        }

        await services.DisposeAsync();
        Npgsql.NpgsqlConnection.ClearAllPools();
        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
