using System.Net;
using Fonoteca.Library.Identify;
using Fonoteca.Library.Needs;
using Fonoteca.Library.Writing;
using Fonoteca.Listening.Accounts;
using Fonoteca.Sdk.MusicBrainz;

namespace Fonoteca.WebApi.Tests;

internal sealed class FakeUnidentifiedFolders : IUnidentifiedFolders
{
    private static readonly UnidentifiedQuestion Question =
        new("fo-1", "Downloads/Blues", 1, "Downloads/Blues", 16, "MP3 320", null, "Blues", "Joe", 2, null, false, DateTimeOffset.UnixEpoch);

    public FilingChoice? Filed { get; private set; }
    public bool Refused { get; private set; }
    public bool Skipped { get; private set; }

    public Task<int> CountAsync(CancellationToken cancellationToken) => Task.FromResult(1);

    public Task<IReadOnlyList<UnidentifiedQuestion>> ListAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<UnidentifiedQuestion>>([Question]);

    public Task<QueuePlace<UnidentifiedQuestion>?> FindAsync(string id, CancellationToken cancellationToken) =>
        Task.FromResult<QueuePlace<UnidentifiedQuestion>?>(id == Question.Id ? new(Question, 1, 1, null, null) : null);

    public Task<IReadOnlyList<MusicBrainzReleaseHit>?> SearchReleasesAsync(string id, string? text, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<MusicBrainzReleaseHit>?>(id == Question.Id ? [new(Guid.Empty, text ?? "from tags", null, null, null, 2, 90, null)] : null);

    public Task<FolderComparison?> CompareAsync(string id, Guid releaseId, int? disc, CancellationToken cancellationToken) =>
        Task.FromResult<FolderComparison?>(id != Question.Id ? null : releaseId == Guid.Empty
            ? throw new FilingRefusedException(FilingRefusal.UnknownRelease)
            : new(new(releaseId, "Album", null, null, 1, 1), 1, 1, 1, [], []));

    public Task<FilingPlan?> PlanAsync(string id, FilingChoice choice, CancellationToken cancellationToken) =>
        Task.FromResult<FilingPlan?>(id != Question.Id ? null : new("A", "B", new(null, null), new(null, null), new(null, null), null, choice.Disc, 1, 0, 0, 0, []));

    public Task<Answered?> FileAsync(string id, FilingChoice choice, CancellationToken cancellationToken)
    {
        if (id != Question.Id)
        {
            return Task.FromResult<Answered?>(null);
        }

        Filed = choice;
        return choice.LeftOut.Contains("bad") ? throw new FilingRefusedException(FilingRefusal.FilesWithoutTrack) : Task.FromResult<Answered?>(new Answered(null));
    }

    public bool Written { get; private set; }

    public Task<FilingWriteResult?> WriteFiledAsync(string id, CancellationToken cancellationToken)
    {
        Written = id == Question.Id;
        return Task.FromResult<FilingWriteResult?>(Written ? new FilingWriteResult(new TagWriteResult(WriteOutcome.DryRun, new TagPlan([], []), [], null), null) : null);
    }

    public Task<Answered?> RefuseAsync(string id, CancellationToken cancellationToken)
    {
        Refused = id == Question.Id;
        return Task.FromResult<Answered?>(Refused ? new Answered(null) : null);
    }

    public Task<Answered?> SkipAsync(string id, CancellationToken cancellationToken)
    {
        Skipped = id == Question.Id;
        return Task.FromResult<Answered?>(Skipped ? new Answered(null) : null);
    }
}

public sealed class UnidentifiedEndpointTests(Postgres postgres)
{
    private const string Release = "11111111-2222-3333-4444-5555555555cd";

    private async Task<(WebApiUnderTest Api, Browser Browser)> SignedInAsync(AccountRoles roles)
    {
        var api = await WebApiUnderTest.StartAsync(postgres);
        await api.AddAsync("ann", roles);
        var browser = api.OpenBrowser();
        await browser.SignInAsync("ann");
        return (api, browser);
    }

    [Fact]
    public async Task AnAccountReadsTheQueueTheCandidatesTheComparisonAndThePlan()
    {
        var (api, ann) = await SignedInAsync(AccountRoles.None);
        await using var _ = api;
        var folder = "/api/needs-you/unidentified/fo-1";

        var one = await Browser.ReadAsync(await ann.GetAsync(folder));
        var candidates = await Browser.ReadAsync(await ann.GetAsync(folder + "/candidates?q=blues"));
        var comparison = await Browser.ReadAsync(await ann.GetAsync($"{folder}/compare?release={Release}"));
        var plan = await Browser.ReadAsync(await ann.GetAsync($"{folder}/preview?release={Release}&disc=2&leftOut=a"));

        Assert.Equal(16, one.GetProperty("question").GetProperty("fileCount").GetInt32());
        Assert.Equal("blues", candidates[0].GetProperty("title").GetString());
        Assert.Equal(1, comparison.GetProperty("fitCount").GetInt32());
        Assert.Equal(2, plan.GetProperty("disc").GetInt32());
    }

    [Fact]
    public async Task ABadReleaseOrDiscIsRefusedBeforeAnyoneIsAsked()
    {
        var (api, ann) = await SignedInAsync(AccountRoles.None);
        await using var _ = api;
        var folder = "/api/needs-you/unidentified/fo-1";

        Assert.Equal(HttpStatusCode.BadRequest, (await ann.GetAsync(folder + "/compare")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await ann.GetAsync($"{folder}/preview?release={Release}&disc=0")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ann.GetAsync($"{folder}/compare?release={Guid.Empty}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ann.GetAsync($"/api/needs-you/unidentified/nothing/compare?release={Release}")).StatusCode);
    }

    [Fact]
    public async Task OnlyAnAdministratorFilesOrRefusesAndAnyAccountMaySkip()
    {
        var (api, ann) = await SignedInAsync(AccountRoles.None);
        await using var _ = api;
        var folder = "/api/needs-you/unidentified/fo-1";

        Assert.Equal(HttpStatusCode.Forbidden, (await ann.PostAsync(folder + "/decision", new { release = Release, disc = 1 })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ann.PostAsync(folder + "/not-an-album", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ann.PostAsync(folder + "/write", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await ann.PostAsync(folder + "/skip", new { })).StatusCode);
        Assert.Null(api.Get<FakeUnidentifiedFolders>().Filed);
        Assert.False(api.Get<FakeUnidentifiedFolders>().Refused);
    }

    [Fact]
    public async Task AnAdministratorFilesAFolderAndARefusalIsTheProblemItIs()
    {
        var (api, ann) = await SignedInAsync(AccountRoles.Admin);
        await using var _ = api;
        var folder = "/api/needs-you/unidentified/fo-1";

        var filed = await ann.PostAsync(folder + "/decision", new { release = Release, disc = 2, leftOut = new[] { "x" } });
        var refused = await ann.PostAsync(folder + "/decision", new { release = Release, disc = 2, leftOut = new[] { "bad" } });
        var badDisc = await ann.PostAsync(folder + "/decision", new { release = Release, disc = 0 });
        var notAlbum = await ann.PostAsync(folder + "/not-an-album", new { });
        var refusedAlbum = api.Get<FakeUnidentifiedFolders>().Refused;
        var missing = await ann.PostAsync("/api/needs-you/unidentified/nothing/not-an-album", new { });

        var written = await ann.PostAsync(folder + "/write", new { });
        var wasWritten = api.Get<FakeUnidentifiedFolders>().Written;
        var writtenMissing = await ann.PostAsync("/api/needs-you/unidentified/nothing/write", new { });

        Assert.Equal(HttpStatusCode.OK, written.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, writtenMissing.StatusCode);
        Assert.True(wasWritten);
        Assert.Equal(HttpStatusCode.OK, filed.StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, refused.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, badDisc.StatusCode);
        Assert.Equal(HttpStatusCode.OK, notAlbum.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.True(refusedAlbum);
    }
}
