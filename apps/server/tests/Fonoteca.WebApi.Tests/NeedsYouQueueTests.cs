using System.Net;
using System.Text.Json;
using Fonoteca.Library.Duplicates;
using Fonoteca.Library.Incomplete;
using Fonoteca.Library.Needs;
using Fonoteca.Library.Quality.Integrity;
using Fonoteca.Listening.Accounts;

namespace Fonoteca.WebApi.Tests;

internal sealed class FakeDuplicates : IDuplicates
{
    private static readonly DuplicateQuestion Question = new(
        "du-1", "So What", "Miles", "Kind of Blue",
        [new("a", 1, "A/01.flac", "FLAC 16/44.1", 10, null), new("b", 1, "B/01.flac", "MP3 320", 5, null)]);

    public string? Kept { get; private set; }

    public Task<IReadOnlyList<DuplicateQuestion>> ListAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<DuplicateQuestion>>(Kept is null ? [Question] : []);

    public async Task<QueuePlace<DuplicateQuestion>?> FindAsync(string id, CancellationToken cancellationToken) =>
        id == Question.Id && (await ListAsync(cancellationToken)).Count > 0 ? new(Question, 1, 1, null, null) : null;

    public Task<Answered?> KeepAsync(string id, string copyId, CancellationToken cancellationToken)
    {
        if (id != Question.Id || Question.Copies.All(copy => copy.Id != copyId))
        {
            return Task.FromResult<Answered?>(null);
        }

        Kept = copyId;
        return Task.FromResult<Answered?>(new Answered(null));
    }
}

internal sealed class FakeIncompleteAlbums : IIncompleteAlbums
{
    private static readonly IncompleteQuestion Question = new("al-1", "Kind of Blue", "Miles", 2, 3, [new(1, 2, "Blue in Green")]);

    public bool Accepted { get; private set; }

    public Task<IReadOnlyList<IncompleteQuestion>> ListAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<IncompleteQuestion>>(Accepted ? [] : [Question]);

    public async Task<QueuePlace<IncompleteQuestion>?> FindAsync(string id, CancellationToken cancellationToken) =>
        id == Question.Id && (await ListAsync(cancellationToken)).Count > 0 ? new(Question, 1, 1, null, null) : null;

    public Task<Answered?> AcceptAsync(string id, CancellationToken cancellationToken)
    {
        Accepted = id == Question.Id;
        return Task.FromResult<Answered?>(Accepted ? new Answered(null) : null);
    }
}

internal sealed class FakeDamagedFiles : IDamagedFiles
{
    private static readonly DamagedQuestion Question = new("so-k", "Broken", null, null, 1, "A/01.flac", "Invalid data", DateTimeOffset.UnixEpoch);

    public Task<IReadOnlyList<DamagedQuestion>> ListAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<DamagedQuestion>>([Question]);

    public Task<QueuePlace<DamagedQuestion>?> FindAsync(string id, CancellationToken cancellationToken) =>
        Task.FromResult<QueuePlace<DamagedQuestion>?>(id == Question.Id ? new(Question, 1, 1, null, null) : null);

    public Task<Answered?> LeaveOutAsync(string id, CancellationToken cancellationToken) =>
        Task.FromResult<Answered?>(id == Question.Id ? new Answered(null) : null);
}

public sealed class NeedsYouQueueTests(Postgres postgres)
{
    private async Task<(WebApiUnderTest Api, Browser Browser)> SignedInAsync(AccountRoles roles)
    {
        var api = await WebApiUnderTest.StartAsync(postgres);
        await api.AddAsync("ann", roles);
        var browser = api.OpenBrowser();
        await browser.SignInAsync("ann");
        return (api, browser);
    }

    [Theory]
    [InlineData("duplicates")]
    [InlineData("incomplete")]
    [InlineData("damaged")]
    public async Task AVisitorWithNoSessionIsRefused(string kind)
    {
        await using var api = await WebApiUnderTest.StartAsync(postgres);

        Assert.Equal(HttpStatusCode.Unauthorized, (await api.OpenBrowser().GetAsync($"/api/needs-you/{kind}")).StatusCode);
    }

    [Fact]
    public async Task AQueueIsListedAndOneQuestionComesWithItsPlaceInTheQueue()
    {
        var (api, ann) = await SignedInAsync(AccountRoles.None);
        await using var _ = api;

        var list = await Browser.ReadAsync(await ann.GetAsync("/api/needs-you/duplicates"));
        var one = await Browser.ReadAsync(await ann.GetAsync("/api/needs-you/duplicates/du-1"));
        var album = await Browser.ReadAsync(await ann.GetAsync("/api/needs-you/incomplete/al-1"));
        var file = await Browser.ReadAsync(await ann.GetAsync("/api/needs-you/damaged/so-k"));

        Assert.Equal("du-1", list[0].GetProperty("id").GetString());
        Assert.Equal(2, one.GetProperty("question").GetProperty("copies").GetArrayLength());
        Assert.Equal(1, one.GetProperty("position").GetInt32());
        Assert.Equal(1, one.GetProperty("total").GetInt32());
        Assert.Equal(2, album.GetProperty("question").GetProperty("missing")[0].GetProperty("position").GetInt32());
        Assert.Equal("Invalid data", file.GetProperty("question").GetProperty("message").GetString());
    }

    [Theory]
    [InlineData("duplicates")]
    [InlineData("incomplete")]
    [InlineData("damaged")]
    public async Task AQuestionThatIsNotOpenIsNotFound(string kind)
    {
        var (api, ann) = await SignedInAsync(AccountRoles.Admin);
        await using var _ = api;

        Assert.Equal(HttpStatusCode.NotFound, (await ann.GetAsync($"/api/needs-you/{kind}/nothing")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ann.PostAsync($"/api/needs-you/{kind}/nothing/decision", new { copyId = "a" })).StatusCode);
    }

    [Fact]
    public async Task OnlyAnAdministratorAnswers()
    {
        var (api, ann) = await SignedInAsync(AccountRoles.None);
        await using var _ = api;

        Assert.Equal(HttpStatusCode.Forbidden, (await ann.PostAsync("/api/needs-you/duplicates/du-1/decision", new { copyId = "a" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ann.PostAsync("/api/needs-you/incomplete/al-1/decision", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ann.PostAsync("/api/needs-you/damaged/so-k/decision", new { })).StatusCode);
        Assert.Null(api.Get<FakeDuplicates>().Kept);
        Assert.False(api.Get<FakeIncompleteAlbums>().Accepted);
    }

    [Fact]
    public async Task AnAdministratorKeepsACopyAndAcceptsAnAlbumAndTheNextQuestionIsGiven()
    {
        var (api, ann) = await SignedInAsync(AccountRoles.Admin);
        await using var _ = api;

        var kept = await ann.PostAsync("/api/needs-you/duplicates/du-1/decision", new { copyId = "b" });
        var accepted = await ann.PostAsync("/api/needs-you/incomplete/al-1/decision", new { });

        Assert.Equal(HttpStatusCode.OK, kept.StatusCode);
        Assert.Equal("b", api.Get<FakeDuplicates>().Kept);
        Assert.True(api.Get<FakeIncompleteAlbums>().Accepted);
        Assert.Equal(JsonValueKind.Null, (await Browser.ReadAsync(kept)).GetProperty("nextId").ValueKind);
        Assert.Equal(HttpStatusCode.NotFound, (await ann.PostAsync("/api/needs-you/duplicates/du-1/decision", new { copyId = "zzz" })).StatusCode);
    }
}
