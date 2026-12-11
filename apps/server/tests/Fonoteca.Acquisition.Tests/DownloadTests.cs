using Fonoteca.Acquisition.Download;
using Fonoteca.Sdk.Downloads;

namespace Fonoteca.Acquisition.Tests;

public sealed class DownloadTests(Postgres postgres)
{
    private static readonly string[] Filed =
        ["The Beatles/Abbey Road/01 Come Together.flac", "The Beatles/Abbey Road/02 Something.flac"];

    [Fact]
    public async Task FilesAnAlbumInTheRootAndLeavesNothingBehind()
    {
        await using var harness = await Harness.CreateAsync(postgres);
        var job = await harness.StartAndFinishAsync();

        Assert.Equal(DownloadState.Done, job.State);
        Assert.Equal(Filed, harness.FilesInRoot());
        Assert.Equal(new byte[] { 4, 5, 6, 7 }, await File.ReadAllBytesAsync(Path.Combine(harness.Root, Filed[1]), TestContext.Current.CancellationToken));
        Assert.True(harness.InboxIsEmpty());
        Assert.Equal(1, harness.Provider.Starts);
        Assert.Equal(1, harness.Provider.Forgets);
        Assert.Equal(1, harness.Filed.Times);
        Assert.False(harness.Provider.SawWrongToken);
    }

    [Fact]
    public async Task AFiledAlbumAndAFailedOneEachAreToldInTheEventLog()
    {
        await using var done = await Harness.CreateAsync(postgres);
        await done.StartAndFinishAsync();
        await using var failed = await Harness.CreateAsync(postgres);
        failed.Provider.State = _ => "failed";
        await failed.StartAndFinishAsync();

        var filed = Assert.Single(done.Events.Told);
        Assert.Equal("Acquisition", filed.Source);
        Assert.StartsWith("Downloaded ", filed.Sentence, StringComparison.Ordinal);
        Assert.Empty(filed.Counts);
        Assert.StartsWith("Could not download ", Assert.Single(failed.Events.Told).Sentence, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AHeldFolderWaitsForAnAnswerAndYesFilesACopyBesideIt()
    {
        await using var harness = await Harness.CreateAsync(postgres);
        var existing = Path.Combine(harness.Root, "The Beatles", "Abbey Road");
        Directory.CreateDirectory(existing);
        await File.WriteAllTextAsync(Path.Combine(existing, "mine.flac"), "mine", TestContext.Current.CancellationToken);

        var asking = await harness.StartAndFinishAsync();
        Assert.Equal(DownloadState.AwaitingAnswer, asking.State);
        Assert.Single(asking.Held);
        Assert.Equal(["The Beatles/Abbey Road/mine.flac"], harness.FilesInRoot());
        Assert.Equal(0, harness.Filed.Times);

        Assert.Equal(AnswerOutcome.Done, await harness.Downloads.AnswerAsync(asking.Id, true, TestContext.Current.CancellationToken));
        var done = await harness.WaitForAsync(asking.Id, DownloadState.Done);

        Assert.Equal(Path.Combine("The Beatles", "Abbey Road (2)"), done.FiledTo);
        Assert.Contains("The Beatles/Abbey Road (2)/01 Come Together.flac", harness.FilesInRoot());
        Assert.Equal("mine", await File.ReadAllTextAsync(Path.Combine(existing, "mine.flac"), TestContext.Current.CancellationToken));
        Assert.Equal(1, harness.Filed.Times);
    }

    [Fact]
    public async Task NoToAHeldAlbumRemovesTheFetchedFiles()
    {
        await using var harness = await Harness.CreateAsync(postgres);
        harness.Held.Answer.Add("The Beatles: Abbey Road (17 songs)");

        var asking = await harness.StartAndFinishAsync();
        Assert.Equal(DownloadState.AwaitingAnswer, asking.State);
        Assert.False(harness.InboxIsEmpty());

        Assert.Equal(AnswerOutcome.Done, await harness.Downloads.AnswerAsync(asking.Id, false, TestContext.Current.CancellationToken));

        Assert.Equal(DownloadState.Cancelled, (await harness.Downloads.FindAsync(asking.Id, TestContext.Current.CancellationToken))!.State);
        Assert.Empty(harness.FilesInRoot());
        Assert.True(harness.InboxIsEmpty());
        Assert.Equal(1, harness.Provider.Forgets);
        Assert.Equal(AnswerOutcome.NotAsking, await harness.Downloads.AnswerAsync(asking.Id, true, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task AFailedPreparationFilesNothing()
    {
        await using var harness = await Harness.CreateAsync(postgres);
        harness.Provider.State = _ => "failed";

        var job = await harness.StartAndFinishAsync();

        Assert.Equal(DownloadState.Failed, job.State);
        Assert.Equal("The provider failed the download", job.Message);
        Assert.Empty(harness.FilesInRoot());
        Assert.True(harness.InboxIsEmpty());
        Assert.Equal(0, harness.Filed.Times);
    }

    [Fact]
    public async Task AProviderThatNeverMovesFailsAfterTheTimeout()
    {
        await using var harness = await Harness.CreateAsync(postgres);
        harness.Provider.State = _ =>
        {
            harness.Time.Advance(TimeSpan.FromMinutes(10));
            return "preparing";
        };

        var job = await harness.StartAndFinishAsync();

        Assert.Equal(DownloadState.Failed, job.State);
        Assert.Contains("has not moved", job.Message);
    }

    [Fact]
    public async Task ATrackShorterThanAnnouncedFailsTheDownloadAndLeavesNoFile()
    {
        await using var harness = await Harness.CreateAsync(postgres);
        harness.Provider.Truncated.Add("t2");

        var job = await harness.StartAndFinishAsync();

        Assert.Equal(DownloadState.Failed, job.State);
        Assert.Contains("bytes", job.Message);
        Assert.Empty(harness.FilesInRoot());
        Assert.True(harness.InboxIsEmpty());
    }

    [Fact]
    public async Task AFileThatIsNotAudioFailsTheDownload()
    {
        await using var harness = await Harness.CreateAsync(postgres);
        harness.Provider.Track = id => new FakeProvider.PreparedTrackBody(id, "ready", null, "exe", 3);

        var job = await harness.StartAndFinishAsync();

        Assert.Equal(DownloadState.Failed, job.State);
        Assert.Empty(harness.FilesInRoot());
    }

    [Fact]
    public async Task ASkippedTrackIsLeftOutAndSaid()
    {
        await using var harness = await Harness.CreateAsync(postgres);
        harness.Provider.Track = id => id == "t1"
            ? new FakeProvider.PreparedTrackBody(id, "skipped", "Not in your region", null, null)
            : new FakeProvider.PreparedTrackBody(id, "ready", null, "flac", 4);

        var job = await harness.StartAndFinishAsync();

        Assert.Equal(DownloadState.Done, job.State);
        Assert.Equal(["The Beatles/Abbey Road/02 Something.flac"], harness.FilesInRoot());
        Assert.Equal("1 of 2 tracks were not on offer", job.Message);
    }

    [Fact]
    public async Task AnAlbumWhereEveryTrackIsSkippedFails()
    {
        await using var harness = await Harness.CreateAsync(postgres);
        harness.Provider.Track = id => new FakeProvider.PreparedTrackBody(id, "skipped", null, null, null);

        var job = await harness.StartAndFinishAsync();

        Assert.Equal(DownloadState.Failed, job.State);
    }

    [Fact]
    public async Task ATrackTheProviderAnswers404ToIsSkipped()
    {
        await using var harness = await Harness.CreateAsync(postgres);
        harness.Provider.Unserved.Add("t1");

        var job = await harness.StartAndFinishAsync();

        Assert.Equal(DownloadState.Done, job.State);
        Assert.Equal(["The Beatles/Abbey Road/02 Something.flac"], harness.FilesInRoot());
    }

    [Fact]
    public async Task TwoDiscsShowTheirNumberInTheFileName()
    {
        await using var harness = await Harness.CreateAsync(postgres);
        harness.Provider.Albums["al-1"] = Albums1.Abbey with
        {
            DiscCount = 2,
            Tracks = [Albums1.Abbey.Tracks[0], Albums1.Abbey.Tracks[1] with { Disc = 2, Position = 1 }],
        };

        await harness.StartAndFinishAsync();

        Assert.Equal(["The Beatles/Abbey Road/1-01 Come Together.flac", "The Beatles/Abbey Road/2-01 Something.flac"], harness.FilesInRoot());
    }

    [Fact]
    public async Task ALibraryThatHoldsTheAlbumAsksEvenWhereTheFolderIsNew()
    {
        await using var harness = await Harness.CreateAsync(postgres);
        harness.Held.Answer.Add("The Beatles: Abbey Road (17 songs)");

        var job = await harness.StartAndFinishAsync();

        Assert.Equal(DownloadState.AwaitingAnswer, job.State);
        Assert.Equal(["The Beatles: Abbey Road (17 songs)"], job.Held);
    }

    [Fact]
    public async Task ARestartResumesWithoutAskingTheProviderToStartAgain()
    {
        await using var harness = await Harness.CreateAsync(postgres);
        harness.Provider.State = _ => "preparing";
        var started = await harness.Downloads.StartAsync("qobuz", "al-1", null, TestContext.Current.CancellationToken);
        harness.StartWorker();
        while (harness.Provider.Polls < 2)
        {
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        await harness.StopWorkerAsync();
        harness.Provider.State = null;
        harness.StartWorker();
        await harness.WaitForAsync(started.Job!.Id, DownloadState.Done);

        Assert.Equal(1, harness.Provider.Starts);
    }

    [Fact]
    public async Task AnInboxInsideARootStopsTheWorker()
    {
        await using var harness = await Harness.CreateAsync(postgres, inboxInRoot: true);
        harness.StartWorker();

        var ended = await harness.WorkerEndAsync();

        Assert.Contains("music root", Assert.IsType<InvalidOperationException>(ended).Message);
    }

    [Fact]
    public async Task CancellingWhileFetchingClearsTheInboxAndTheProviderCopy()
    {
        await using var harness = await Harness.CreateAsync(postgres);
        harness.Provider.State = _ => "preparing";
        var started = await harness.Downloads.StartAsync("qobuz", "al-1", null, TestContext.Current.CancellationToken);
        harness.StartWorker();
        await harness.WaitForAsync(started.Job!.Id, DownloadState.Fetching);
        while (harness.Provider.Polls < 2)
        {
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        Assert.True(await harness.Downloads.CancelAsync(started.Job.Id, TestContext.Current.CancellationToken));
        while (harness.Provider.Forgets == 0)
        {
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        Assert.Equal(DownloadState.Cancelled, (await harness.Downloads.FindAsync(started.Job.Id, TestContext.Current.CancellationToken))!.State);
        Assert.True(harness.InboxIsEmpty());
        Assert.Empty(harness.FilesInRoot());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CancellingAfterTheLastTrackClearsTheInboxAndTheProviderCopy(bool libraryHoldsIt)
    {
        await using var harness = await Harness.CreateAsync(postgres);
        if (libraryHoldsIt)
        {
            harness.Held.Answer.Add("The Beatles: Abbey Road (17 songs)");
        }

        Guid id = default;
        harness.Held.WhileAsked = async () => Assert.True(await harness.Downloads.CancelAsync(id, TestContext.Current.CancellationToken));
        var started = await harness.Downloads.StartAsync("qobuz", "al-1", null, TestContext.Current.CancellationToken);
        id = started.Job!.Id;
        harness.StartWorker();
        await harness.WaitForAsync(id, DownloadState.Cancelled);
        while (harness.Provider.Forgets == 0)
        {
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        Assert.True(harness.InboxIsEmpty());
        Assert.Empty(harness.FilesInRoot());
    }

    [Fact]
    public async Task ATrackIdThatCollapsesAUrlFailsTheDownload()
    {
        await using var harness = await Harness.CreateAsync(postgres);
        harness.Provider.Track = id => new FakeProvider.PreparedTrackBody("..", "ready", null, "flac", 3);

        var job = await harness.StartAndFinishAsync();

        Assert.Equal(DownloadState.Failed, job.State);
        Assert.Empty(harness.FilesInRoot());
    }

    [Fact]
    public async Task ADownloadThatThrowsUnexpectedlyFailsAloneAndTheWorkerGoesOn()
    {
        await using var harness = await Harness.CreateAsync(postgres);
        harness.Provider.Albums["al-2"] = Albums1.Abbey with { Id = "al-2", Title = "Revolver" };
        harness.Filed.Fails = true;
        var first = await harness.Downloads.StartAsync("qobuz", "al-1", null, TestContext.Current.CancellationToken);
        harness.StartWorker();
        await harness.WaitForAsync(first.Job!.Id, DownloadState.Done, DownloadState.Failed);

        harness.Filed.Fails = false;
        var second = await harness.Downloads.StartAsync("qobuz", "al-2", null, TestContext.Current.CancellationToken);

        Assert.Equal(DownloadState.Done, (await harness.WaitForAsync(second.Job!.Id, DownloadState.Done, DownloadState.Failed)).State);
    }

    [Fact]
    public async Task OnlyOneDownloadOfAnAlbumIsActive()
    {
        await using var harness = await Harness.CreateAsync(postgres);
        var first = await harness.Downloads.StartAsync("qobuz", "al-1", null, TestContext.Current.CancellationToken);
        var second = await harness.Downloads.StartAsync("qobuz", "al-1", null, TestContext.Current.CancellationToken);

        Assert.Equal(StartOutcome.AlreadyActive, second.Outcome);
        Assert.Equal(first.Job!.Id, second.Job!.Id);
    }

    [Fact]
    public async Task RefusesWhatCannotBeStarted()
    {
        await using var harness = await Harness.CreateAsync(postgres);
        Task<StartResult> Start(string provider, string album, string[]? tracks = null) =>
            harness.Downloads.StartAsync(provider, album, tracks, TestContext.Current.CancellationToken);

        Assert.Equal(StartOutcome.NoSuchProvider, (await Start("other", "al-1")).Outcome);
        Assert.Equal(StartOutcome.NoSuchAlbum, (await Start("qobuz", "al-9")).Outcome);
        Assert.Equal(StartOutcome.BadId, (await Start("qobuz", "..")).Outcome);
        Assert.Equal(StartOutcome.BadId, (await Start("qobuz", "al-1", ["t\n1"])).Outcome);
        Assert.Equal(StartOutcome.NoSuchTrack, (await Start("qobuz", "al-1", ["t9"])).Outcome);
        Assert.Equal(StartOutcome.NoSuchTrack, (await Start("qobuz", "al-1", [])).Outcome);

        harness.Provider.Problem = "No subscription";
        var cannot = await Start("qobuz", "al-1");
        Assert.Equal(StartOutcome.CannotDownload, cannot.Outcome);
        Assert.Equal("No subscription", cannot.Problem);
        Assert.Empty(await harness.Downloads.GetAllAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task CancellingAQueuedDownloadEndsItAndAFinishedOneCannotBeCancelled()
    {
        await using var harness = await Harness.CreateAsync(postgres);
        var queued = (await harness.Downloads.StartAsync("qobuz", "al-1", null, TestContext.Current.CancellationToken)).Job!;

        Assert.True(await harness.Downloads.CancelAsync(queued.Id, TestContext.Current.CancellationToken));
        Assert.False(await harness.Downloads.CancelAsync(queued.Id, TestContext.Current.CancellationToken));
        Assert.Equal(DownloadState.Cancelled, (await harness.Downloads.FindAsync(queued.Id, TestContext.Current.CancellationToken))!.State);

        var done = await harness.StartAndFinishAsync();
        Assert.Equal(DownloadState.Done, done.State);
        Assert.False(await harness.Downloads.CancelAsync(done.Id, TestContext.Current.CancellationToken));
        Assert.Equal(1, harness.Provider.Starts);
    }

    [Fact]
    public async Task EndedDownloadsAreForgottenAfterAWhile()
    {
        await using var harness = await Harness.CreateAsync(postgres, options => options.KeepEndedFor = TimeSpan.FromDays(1));
        var job = await harness.StartAndFinishAsync();
        Assert.Single(await harness.Downloads.GetAllAsync(TestContext.Current.CancellationToken));

        harness.Time.Advance(TimeSpan.FromDays(2));
        var next = await harness.Downloads.StartAsync("qobuz", "al-1", null, TestContext.Current.CancellationToken);
        await harness.WaitForAsync(next.Job!.Id, DownloadState.Done, DownloadState.AwaitingAnswer);

        Assert.DoesNotContain(await harness.Downloads.GetAllAsync(TestContext.Current.CancellationToken), listed => listed.Id == job.Id);
    }

    [Fact]
    public async Task ASearchAndAnAlbumAreReadFromTheProvider()
    {
        await using var harness = await Harness.CreateAsync(postgres);

        Assert.Equal("Abbey Road", (await harness.Downloads.SearchAsync("qobuz", "abbey", TestContext.Current.CancellationToken))!.Single().Title);
        Assert.Null(await harness.Downloads.SearchAsync("other", "abbey", TestContext.Current.CancellationToken));
        Assert.Equal(2, (await harness.Downloads.FindAlbumAsync("qobuz", "al-1", TestContext.Current.CancellationToken))!.Tracks.Count);
        Assert.Null(await harness.Downloads.FindAlbumAsync("qobuz", "al-9", TestContext.Current.CancellationToken));
        Assert.Equal("Qobuz", (await harness.Downloads.GetProvidersAsync(TestContext.Current.CancellationToken)).Single().Name);
    }
}
