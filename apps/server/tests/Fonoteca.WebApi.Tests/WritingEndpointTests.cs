using System.Net;
using System.Net.Http.Json;
using Fonoteca.Library.Browsing;
using Fonoteca.Library.Organise;
using Fonoteca.Library.Writing;
using Fonoteca.Listening.Accounts;

namespace Fonoteca.WebApi.Tests;

internal sealed class FakeWriting : ILibraryWriting, IFileManager
{
    public List<(string Id, TagSet Edit, string By, MusicScope Scope)> Written { get; } = [];
    public List<AlbumEdit> AlbumEdits { get; } = [];
    public List<string> Acts { get; } = [];
    public (string?, long?)? Uploaded { get; set; }
    public ManageRefusal? Refuses { get; set; }

    private static readonly TagPlan Plan = new([], []);

    public Task<TagPlan?> PlanFileAsync(string songId, TagSet edit, MusicScope scope, CancellationToken cancellationToken) =>
        Task.FromResult<TagPlan?>(songId == "so-none" ? null : Plan);

    public Task<TagPlan?> PlanAlbumAsync(string albumId, AlbumEdit edit, MusicScope scope, CancellationToken cancellationToken) =>
        Task.FromResult<TagPlan?>(albumId == "al-none" ? null : Plan);

    public Task<TagWriteResult?> WriteFileAsync(string songId, TagSet edit, string by, MusicScope scope, CancellationToken cancellationToken)
    {
        if (TagPlanner.Refusal(edit) is { } reason)
        {
            throw new TagEditRefusedException(reason);
        }

        Written.Add((songId, edit, by, scope));
        return Task.FromResult<TagWriteResult?>(songId == "so-none" ? null : new TagWriteResult(WriteOutcome.DryRun, Plan, [], 7));
    }

    public Task<TagWriteResult?> WriteAlbumAsync(string albumId, AlbumEdit edit, string by, MusicScope scope, CancellationToken cancellationToken)
    {
        AlbumEdits.Add(edit);
        return Task.FromResult<TagWriteResult?>(new TagWriteResult(WriteOutcome.Written, Plan, [], 8));
    }

    public Task<IReadOnlyList<HistoryEntry>?> GetHistoryAsync(string albumId, MusicScope scope, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<HistoryEntry>?>(albumId == "al-none" ? null : [new HistoryEntry(1, DateTimeOffset.UnixEpoch, JournalKind.TagsWritten, "Tags written", "ann", false, false)]);

    public Task<UndoResult?> UndoAsync(string albumId, long entryId, MusicScope scope, CancellationToken cancellationToken)
    {
        Acts.Add($"undo {albumId} {entryId}");
        return Task.FromResult<UndoResult?>(albumId == "al-none" ? null : new UndoResult([entryId], null));
    }

    public Task<ManagedChange?> RenameAsync(string folderId, string? name, string newName, string by, MusicScope scope, CancellationToken cancellationToken)
    {
        Acts.Add($"rename {folderId} {name} {newName}");
        return Task.FromResult(Result(folderId));
    }

    public Task<ManagedChange?> TrashAsync(string folderId, string? name, string by, MusicScope scope, CancellationToken cancellationToken)
    {
        Acts.Add($"trash {folderId} {name}");
        return Task.FromResult(Result(folderId));
    }

    public async Task<ManagedChange?> UploadAsync(string folderId, string name, Stream body, long? expectedLength, string by, MusicScope scope, CancellationToken cancellationToken)
    {
        var first = new byte[1];
        await body.ReadExactlyAsync(first, cancellationToken);
        Acts.Add($"upload {folderId} {name} {first[0]}");
        Uploaded = (name, expectedLength);
        return Result(folderId);
    }

    private ManagedChange? Result(string folderId) =>
        Refuses is { } refusal ? throw new FileManagerRefusedException(refusal, "no")
        : folderId == "fo-none" ? null
        : new ManagedChange(3, "Did it", "a/b");
}

public sealed class WritingEndpointTests(Postgres postgres)
{
    private async Task<(WebApiUnderTest Api, Browser Browser, FakeWriting Writing)> StartAsync(AccountRoles roles)
    {
        var api = await WebApiUnderTest.StartAsync(postgres);
        await api.AddAsync("ann", roles);
        var browser = api.OpenBrowser();
        await browser.SignInAsync("ann");
        return (api, browser, api.Get<FakeWriting>());
    }

    [Fact]
    public async Task AnEditNamesFieldsAsTheTypeDoesAndGoesToTheWriterWithTheAccountsNameAndFolders()
    {
        var (api, ann, writing) = await StartAsync(AccountRoles.CoverArt);
        await using var _ = api;

        var response = await ann.PutAsync("/api/library/files/so-1/tags", new { edits = new Dictionary<string, string[]?> { ["genre"] = ["Jazz", "Soul"], ["Comment"] = null } });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var written = Assert.Single(writing.Written);
        Assert.Equal(("so-1", "ann"), (written.Id, written.By));
        Assert.Equal(["Jazz", "Soul"], written.Edit.Get(TagField.Genre));
        Assert.True(written.Edit.IsNamed(TagField.Comment));
        Assert.Empty(written.Edit.Get(TagField.Comment));
    }

    [Fact]
    public async Task AnUnknownFieldANumberForANameAndAnEditNoFileCanTakeAreRefusedWith400()
    {
        var (api, ann, _) = await StartAsync(AccountRoles.CoverArt);
        await using var _ = api;

        foreach (var edits in new[] { new Dictionary<string, string[]?> { ["colour"] = ["red"] }, new() { ["3"] = ["x"] }, new() { ["track"] = ["0"] } })
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await ann.PutAsync("/api/library/files/so-1/tags", new { edits })).StatusCode);
        }
    }

    [Fact]
    public async Task OnlyAnEditorWritesAndOnlyAnAdministratorStepsBack()
    {
        var (api, ann, writing) = await StartAsync(AccountRoles.Stream);
        await using var _ = api;

        Assert.Equal(HttpStatusCode.Forbidden, (await ann.PutAsync("/api/library/files/so-1/tags", new { edits = new Dictionary<string, string[]?>() })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ann.PutAsync("/api/library/albums/al-1/tags", new { album = new Dictionary<string, string[]?>() })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ann.PostAsync("/api/library/files/so-1/tags/plan", new { edits = new Dictionary<string, string[]?>() })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ann.PostAsync("/api/library/albums/al-1/undo", new { entryId = 1 })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await ann.GetAsync("/api/library/albums/al-1/history")).StatusCode);
        Assert.Empty(writing.Written);
        Assert.Empty(writing.Acts);
    }

    [Fact]
    public async Task AnAlbumEditCarriesTheAlbumsFieldsAndEachFilesOwnAndAMissingAlbumIs404()
    {
        var (api, ann, writing) = await StartAsync(AccountRoles.Admin);
        await using var _ = api;

        var response = await ann.PutAsync(
            "/api/library/albums/al-1/tags",
            new { album = new Dictionary<string, string[]?> { ["genre"] = ["Jazz"] }, files = new Dictionary<string, Dictionary<string, string[]?>> { ["so-2"] = new() { ["title"] = ["Two"] } } });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var edit = Assert.Single(writing.AlbumEdits);
        Assert.Equal(["Jazz"], edit.Album.Get(TagField.Genre));
        Assert.Equal(["Two"], edit.Files["so-2"].Get(TagField.Title));
        Assert.Equal(HttpStatusCode.NotFound, (await ann.GetAsync("/api/library/albums/al-none/history")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ann.PostAsync("/api/library/albums/al-none/undo", new { entryId = 1 })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await ann.PostAsync("/api/library/albums/al-1/undo", new { entryId = 4 })).StatusCode);
        Assert.Contains("undo al-1 4", writing.Acts);
    }

    [Fact]
    public async Task RenameAndTrashAreAnAdministratorsAndUploadNeedsTheUploadRole()
    {
        var (api, ann, writing) = await StartAsync(AccountRoles.Upload);
        await using var _ = api;

        Assert.Equal(HttpStatusCode.Forbidden, (await ann.PostAsync("/api/library/folders/fo-1/rename", new { name = "a.flac", newName = "b.flac" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ann.PostAsync("/api/library/folders/fo-1/trash", new { name = "a.flac" })).StatusCode);
        var upload = await ann.SendAsync(HttpMethod.Post, "/api/library/folders/fo-1/files?name=booklet.jpg", new ByteArrayContent([5, 6]));

        Assert.Equal(HttpStatusCode.OK, upload.StatusCode);
        Assert.Equal(("booklet.jpg", 2L), writing.Uploaded);
        Assert.Equal(["upload fo-1 booklet.jpg 5"], writing.Acts);
        Assert.Equal(HttpStatusCode.BadRequest, (await ann.SendAsync(HttpMethod.Post, "/api/library/folders/fo-1/files", new ByteArrayContent([1]))).StatusCode);
    }

    [Fact]
    public async Task ARefusalOfTheFileManagerIsTheStatusItDeservesAndAnUnknownFolderIs404()
    {
        var (api, ann, writing) = await StartAsync(AccountRoles.Admin);
        await using var _ = api;

        Assert.Equal(HttpStatusCode.NotFound, (await ann.PostAsync("/api/library/folders/fo-none/trash", new { name = "a" })).StatusCode);
        foreach (var (refusal, status) in new[]
        {
            (ManageRefusal.InvalidName, HttpStatusCode.BadRequest),
            (ManageRefusal.Exists, HttpStatusCode.Conflict),
            (ManageRefusal.NoTrash, HttpStatusCode.Conflict),
            (ManageRefusal.Linked, HttpStatusCode.Forbidden),
            (ManageRefusal.NotOnDisk, HttpStatusCode.NotFound),
        })
        {
            writing.Refuses = refusal;
            Assert.Equal(status, (await ann.PostAsync("/api/library/folders/fo-1/rename", new { name = "a", newName = "b" })).StatusCode);
        }
    }
}
