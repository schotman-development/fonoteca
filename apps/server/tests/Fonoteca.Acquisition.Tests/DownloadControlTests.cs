using Fonoteca.Acquisition.Download;
using Fonoteca.Acquisition.Upgrade;

namespace Fonoteca.Acquisition.Tests;

public sealed class DownloadControlTests(Postgres postgres)
{
    private static readonly CancellationToken Cancellation = TestContext.Current.CancellationToken;

    private static async Task<Harness> HoldingAnMp3AlbumAsync(Postgres postgres)
    {
        var harness = await Harness.CreateAsync(postgres);
        var folder = Path.Combine(harness.Root, "Old", "Abbey Road");
        Directory.CreateDirectory(folder);
        await File.WriteAllTextAsync(Path.Combine(folder, "01 Come Together.mp3"), "old1", Cancellation);
        await File.WriteAllTextAsync(Path.Combine(folder, "02 Something.mp3"), "old2", Cancellation);
        await File.WriteAllTextAsync(Path.Combine(folder, "cover.jpg"), "sleeve", Cancellation);
        harness.Quality.Albums["a1"] = new HeldAlbum("a1", "The Beatles", "Abbey Road", 1969, "MP3 128", HeldTier.Lossy, 2);
        harness.Quality.Songs["a1"] =
        [
            new HeldSong("Come Together", null, 1, 1, "Old/Abbey Road/01 Come Together.mp3"),
            new HeldSong("Something", null, 2, 1, "Old/Abbey Road/02 Something.mp3"),
        ];
        harness.Held.Answer.Add("The Beatles: Abbey Road (2 songs)");
        return harness;
    }

    [Fact]
    public async Task AReplacementArchivesTheOldFilesOutsideTheRootsAndFilesTheNewOnesInTheirFolder()
    {
        await using var harness = await HoldingAnMp3AlbumAsync(postgres);

        var started = await harness.Downloads.StartReplacementAsync("qobuz", "al-1", "a1", Cancellation);
        Assert.Equal(StartOutcome.Started, started.Outcome);
        Assert.Equal(("a1", "MP3 128"), (started.Job!.ReplacesAlbumId, started.Job.ReplacesFormat));
        harness.StartWorker();
        var job = await harness.WaitForAsync(started.Job.Id, DownloadState.Done, DownloadState.Failed, DownloadState.AwaitingAnswer);

        Assert.Equal(DownloadState.Done, job.State);
        Assert.Equal(
            ["Old/Abbey Road/01 Come Together.flac", "Old/Abbey Road/02 Something.flac", "Old/Abbey Road/cover.jpg"],
            harness.FilesInRoot());
        var archived = Directory.EnumerateFiles(harness.Replaced, "*", SearchOption.AllDirectories)
            .Where(file => Path.GetFileName(file) != ".archived")
            .Select(file => Path.GetRelativePath(Path.Combine(harness.Replaced, started.Job.Id.ToString("N")), file))
            .Order();
        Assert.Equal(["1/Old/Abbey Road/01 Come Together.mp3", "1/Old/Abbey Road/02 Something.mp3"], archived);
        Assert.Equal(Path.Combine("Old", "Abbey Road"), job.FiledTo);
        Assert.Equal(1, harness.Filed.Times);
    }

    [Fact]
    public async Task AReplacementIsRefusedBeforeAnythingIsFetchedWhenFileWritesAreOff()
    {
        await using var harness = await HoldingAnMp3AlbumAsync(postgres);
        harness.Writes.FileWritesAllowed = false;

        var started = await harness.Downloads.StartReplacementAsync("qobuz", "al-1", "a1", Cancellation);

        Assert.Equal(StartOutcome.ReplacementNotAllowed, started.Outcome);
        Assert.Equal(0, harness.Provider.Starts);
        Assert.Empty(await harness.Downloads.GetAllAsync(Cancellation));
    }

    [Fact]
    public async Task AReplacementIsRefusedWhenNoArchiveFolderIsConfigured()
    {
        await using var harness = await Harness.CreateAsync(postgres, options => options.ReplacedPath = "");
        harness.Quality.Albums["a1"] = new HeldAlbum("a1", "The Beatles", "Abbey Road", 1969, "MP3 128", HeldTier.Lossy, 2);

        Assert.Equal(StartOutcome.ReplacementNotAllowed, (await harness.Downloads.StartReplacementAsync("qobuz", "al-1", "a1", Cancellation)).Outcome);
    }

    [Fact]
    public async Task AReplacementIsRefusedForAnotherAlbumANoUpgradeAndAnAlbumTheLibraryLacks()
    {
        await using var harness = await HoldingAnMp3AlbumAsync(postgres);
        harness.Quality.Albums["other"] = new HeldAlbum("other", "The Beatles", "Revolver", 1966, "MP3 128", HeldTier.Lossy, 2);
        harness.Quality.Albums["cd"] = new HeldAlbum("cd", "The Beatles", "Abbey Road", 1969, "FLAC 16/44.1", HeldTier.CdQuality, 2);

        Assert.Equal(StartOutcome.NotTheSameAlbum, (await harness.Downloads.StartReplacementAsync("qobuz", "al-1", "other", Cancellation)).Outcome);
        Assert.Equal(StartOutcome.NotAnUpgrade, (await harness.Downloads.StartReplacementAsync("qobuz", "al-1", "cd", Cancellation)).Outcome);
        Assert.Equal(StartOutcome.NoSuchHeldAlbum, (await harness.Downloads.StartReplacementAsync("qobuz", "al-1", "gone", Cancellation)).Outcome);
        Assert.Equal(0, harness.Provider.Starts);
    }

    [Fact]
    public async Task ReplacementStopsIfFileWritesAreSwitchedOffBeforeFilingAndKeepsTheOldFiles()
    {
        await using var harness = await HoldingAnMp3AlbumAsync(postgres);
        var started = await harness.Downloads.StartReplacementAsync("qobuz", "al-1", "a1", Cancellation);
        harness.Writes.FileWritesAllowed = false;
        harness.StartWorker();

        var job = await harness.WaitForAsync(started.Job!.Id, DownloadState.Failed, DownloadState.Done);

        Assert.Equal(DownloadState.Failed, job.State);
        Assert.Contains("Old/Abbey Road/01 Come Together.mp3", harness.FilesInRoot());
        Assert.False(Directory.Exists(harness.Replaced));
    }

    [Fact]
    public async Task AFinishedJobSaysWhatItWasAndWhereItIs()
    {
        await using var harness = await Harness.CreateAsync(postgres);
        harness.Provider.Albums["al-1"] = Albums1.Abbey with { CoverUrl = "http://cover.test/1.jpg" };
        harness.Quality.Folders[(1, "The Beatles/Abbey Road")] = "lib-9";

        var job = await harness.StartAndFinishAsync();

        Assert.Equal(DownloadState.Done, job.State);
        Assert.Equal(("http://cover.test/1.jpg", "FLAC 16/44.1", 1969), (job.CoverUrl, job.Format, job.Year));
        Assert.Equal((7L, 7L, false), (job.BytesDone, job.BytesTotal, job.BytesTotalIsEstimate));
        Assert.Equal("lib-9", job.FiledAlbumId);
        Assert.Null(job.ReplacesAlbumId);

        harness.Quality.Folders.Clear();
        Assert.Equal("lib-9", (await harness.Downloads.FindAsync(job.Id, Cancellation))!.FiledAlbumId);
    }

    [Fact]
    public async Task AQueuedJobShowsAnEstimatedSize()
    {
        await using var harness = await Harness.CreateAsync(postgres);

        var queued = (await harness.Downloads.StartAsync("qobuz", "al-1", null, Cancellation)).Job!;

        Assert.True(queued.BytesTotalIsEstimate);
        Assert.Equal((long)((259000 + 183000) / 1000d * 16 * 44100 * 2 / 8 * 0.6), queued.BytesTotal);
    }

    [Fact]
    public async Task APausedDownloadKeepsItsPlaceAtTheProviderAndResumesWhereItWas()
    {
        await using var harness = await Harness.CreateAsync(postgres);
        harness.Provider.State = _ => "preparing";
        var started = (await harness.Downloads.StartAsync("qobuz", "al-1", null, Cancellation)).Job!;
        harness.StartWorker();
        await harness.WaitForAsync(started.Id, DownloadState.Fetching);

        Assert.True(await harness.Downloads.PauseAsync(started.Id, Cancellation));
        await Task.Delay(200, Cancellation);

        Assert.Equal(DownloadState.Paused, (await harness.Downloads.FindAsync(started.Id, Cancellation))!.State);
        Assert.Equal(0, harness.Provider.Forgets);
        Assert.False(await harness.Downloads.PauseAsync(started.Id, Cancellation));
        Assert.Equal(StartOutcome.AlreadyActive, (await harness.Downloads.StartAsync("qobuz", "al-1", null, Cancellation)).Outcome);

        harness.Provider.State = null;
        Assert.True(await harness.Downloads.ResumeAsync(started.Id, Cancellation));
        await harness.WaitForAsync(started.Id, DownloadState.Done);

        Assert.Equal(1, harness.Provider.Starts);
        Assert.Equal(2, harness.FilesInRoot().Length);
        Assert.False(await harness.Downloads.ResumeAsync(started.Id, Cancellation));
    }

    [Fact]
    public async Task PauseAllHoldsEveryQueuedDownloadAndResumeAllReleasesThem()
    {
        await using var harness = await Harness.CreateAsync(postgres);
        harness.Provider.Albums["al-2"] = Albums1.Abbey with { Id = "al-2", Title = "Revolver" };
        var first = (await harness.Downloads.StartAsync("qobuz", "al-1", null, Cancellation)).Job!;
        var second = (await harness.Downloads.StartAsync("qobuz", "al-2", null, Cancellation)).Job!;

        Assert.Equal(2, await harness.Downloads.PauseAllAsync(Cancellation));
        harness.StartWorker();
        await Task.Delay(200, Cancellation);
        Assert.All(await harness.Downloads.GetAllAsync(Cancellation), job => Assert.Equal(DownloadState.Paused, job.State));
        Assert.Equal(0, harness.Provider.Starts);

        Assert.Equal(2, await harness.Downloads.ResumeAllAsync(Cancellation));
        await harness.WaitForAsync(first.Id, DownloadState.Done);
        await harness.WaitForAsync(second.Id, DownloadState.Done);
    }

    [Fact]
    public async Task APausedDownloadCanBeCancelledAndItsFilesGo()
    {
        await using var harness = await Harness.CreateAsync(postgres);
        var started = (await harness.Downloads.StartAsync("qobuz", "al-1", null, Cancellation)).Job!;
        await harness.Downloads.PauseAsync(started.Id, Cancellation);

        Assert.True(await harness.Downloads.CancelAsync(started.Id, Cancellation));

        Assert.Equal(DownloadState.Cancelled, (await harness.Downloads.FindAsync(started.Id, Cancellation))!.State);
        Assert.True(harness.InboxIsEmpty());
    }

    [Fact]
    public async Task ARetryKeepsTheTracksThatWereChosen()
    {
        await using var harness = await Harness.CreateAsync(postgres);
        harness.Provider.State = _ => "failed";
        var started = (await harness.Downloads.StartAsync("qobuz", "al-1", ["t2"], Cancellation)).Job!;
        harness.StartWorker();
        var failed = await harness.WaitForAsync(started.Id, DownloadState.Failed);
        Assert.Equal(DownloadState.Failed, failed.State);

        harness.Provider.State = null;
        Assert.Equal(RetryOutcome.Done, await harness.Downloads.RetryAsync(started.Id, Cancellation));
        var done = await harness.WaitForAsync(started.Id, DownloadState.Done, DownloadState.Failed);

        Assert.Equal(DownloadState.Done, done.State);
        Assert.Null(done.Message);
        Assert.Equal(2, harness.Provider.Starts);
        Assert.All(harness.Provider.StartBodies, body => Assert.Contains("\"trackIds\":[\"t2\"]", body));
    }

    [Fact]
    public async Task OnlyAFailedDownloadIsRetriedAndNotWhileAnotherOfTheAlbumIsUnderWay()
    {
        await using var harness = await Harness.CreateAsync(postgres);
        harness.Provider.State = _ => "failed";
        var first = (await harness.Downloads.StartAsync("qobuz", "al-1", null, Cancellation)).Job!;
        harness.StartWorker();
        await harness.WaitForAsync(first.Id, DownloadState.Failed);
        harness.Provider.State = _ => "preparing";
        var second = (await harness.Downloads.StartAsync("qobuz", "al-1", null, Cancellation)).Job!;

        Assert.Equal(RetryOutcome.AlreadyActive, await harness.Downloads.RetryAsync(first.Id, Cancellation));
        Assert.Equal(RetryOutcome.NotFailed, await harness.Downloads.RetryAsync(second.Id, Cancellation));
        Assert.Equal(RetryOutcome.NoSuchDownload, await harness.Downloads.RetryAsync(Guid.NewGuid(), Cancellation));
        Assert.Equal(DownloadState.Failed, (await harness.Downloads.FindAsync(first.Id, Cancellation))!.State);
    }
}
