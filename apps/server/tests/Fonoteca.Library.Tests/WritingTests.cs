using Fonoteca.Library.Browsing;
using Fonoteca.Library.Catalogue;
using Fonoteca.Library.Organise;
using Fonoteca.Library.Writing;

namespace Fonoteca.Library.Tests;

public sealed class WritingTests(Postgres postgres)
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static TagSet Tags(params (TagField Field, string[] Values)[] fields) =>
        new(fields.ToDictionary(each => each.Field, each => (IReadOnlyList<string>)each.Values));

    private static async Task<(TestLibrary Library, string AlbumId, string[] SongIds)> AlbumOfThreeAsync(Postgres postgres, string extension = "flac")
    {
        var library = await TestLibrary.CreateAsync(postgres);
        for (var track = 1; track <= 3; track++)
        {
            library.Add(1, $"Miles/Kind/0{track}.{extension}", 200 + track * 10, $"title=Song {track}", "album=Kind", "artist=Miles", $"track={track}", "genre=Jazz");
        }

        await library.ScanAsync();
        var album = (await library.Get<ILibraryAlbums>().GetListAsync(new AlbumListQuery(MusicScope.Everything), Cancel)).Items.Single();
        var songs = (await library.Get<ILibrarySongs>().GetListAsync(new SongListQuery(MusicScope.Everything), Cancel)).Items;
        return (library, album.Id, [.. songs.Select(song => song.Id)]);
    }

    private static string Path1(TestLibrary library, string path) => Path.Combine(library.Root(1), path);

    [Theory]
    [InlineData("flac")]
    [InlineData("mp3")]
    [InlineData("m4a")]
    public async Task AnAlbumEditIsWrittenToEveryFileAndWhatWasNotAskedStays(string extension)
    {
        var (library, albumId, _) = await AlbumOfThreeAsync(postgres, extension);
        await using var _ = library;
        var path = Path1(library, $"Miles/Kind/02.{extension}");
        var before = new FileInfo(path).Length;

        var result = await library.Get<ILibraryWriting>().WriteAlbumAsync(
            albumId,
            new AlbumEdit(
                Tags((TagField.Genre, ["Jazz", "Modal Jazz"]), (TagField.Label, ["Jazz Images"]), (TagField.ReleaseId, ["8E8A594F-2175-38C7-A871-ABB68EC363E7"])),
                new Dictionary<string, TagSet>()),
            "chris",
            MusicScope.Everything,
            Cancel);

        Assert.Equal(WriteOutcome.Written, result!.Outcome);
        Assert.Equal(3, result.Plan.Files.Count);
        Assert.Empty(result.Refused);
        var written = AtlTagsOf(path);
        Assert.Equal(["Jazz", "Modal Jazz"], written.Get(TagField.Genre));
        Assert.Equal(["Jazz Images"], written.Get(TagField.Label));
        Assert.Equal(["8e8a594f-2175-38c7-a871-abb68ec363e7"], written.Get(TagField.ReleaseId));
        Assert.Equal(["Song 2"], written.Get(TagField.Title));
        Assert.Equal(["Miles"], written.Get(TagField.Artist));
        Assert.Equal(["2"], written.Get(TagField.Track));
        Assert.True(new FileInfo(path).Length > 0 && before > 0);
        Assert.Empty(Directory.EnumerateFiles(Path.GetDirectoryName(path)!, ".fonoteca-*"));
    }

    [Fact]
    public async Task AFileOwnEditGoesOnlyToThatFileAndTheScanThenSeesTheNewTags()
    {
        var (library, albumId, songIds) = await AlbumOfThreeAsync(postgres);
        await using var _ = library;
        var writing = library.Get<ILibraryWriting>();

        var result = await writing.WriteFileAsync(songIds[1], Tags((TagField.Title, ["Renamed song"])), "chris", MusicScope.Everything, Cancel);
        await library.ScanAsync();

        Assert.Equal(WriteOutcome.Written, result!.Outcome);
        var titles = (await library.Get<ILibrarySongs>().GetListAsync(new SongListQuery(MusicScope.Everything), Cancel)).Items.Select(song => song.Title);
        Assert.Contains("Renamed song", titles);
        Assert.Equal(3, titles.Count());
        Assert.Equal(WriteOutcome.NothingToDo, (await writing.WriteFileAsync(songIds[1], Tags((TagField.Title, ["Renamed song"])), "chris", MusicScope.Everything, Cancel))!.Outcome);
        Assert.NotNull(albumId);
    }

    [Fact]
    public async Task WithWritesOffThePlanIsRecordedAsADryRunAndNoFileMoves()
    {
        var (library, albumId, _) = await AlbumOfThreeAsync(postgres);
        await using var _ = library;
        library.FileWritesAllowed = false;
        var path = Path1(library, "Miles/Kind/01.flac");
        var modified = File.GetLastWriteTimeUtc(path);

        var result = await library.Get<ILibraryWriting>().WriteAlbumAsync(
            albumId, new AlbumEdit(Tags((TagField.Genre, ["Modal Jazz"])), new Dictionary<string, TagSet>()), "chris", MusicScope.Everything, Cancel);

        Assert.Equal(WriteOutcome.DryRun, result!.Outcome);
        Assert.Equal("Genre on 3 files", result.Plan.Describe());
        Assert.Equal(["Jazz"], AtlTagsOf(path).Get(TagField.Genre));
        Assert.Equal(modified, File.GetLastWriteTimeUtc(path));
        var entry = Assert.Single((await library.Get<ILibraryWriting>().GetHistoryAsync(albumId, MusicScope.Everything, Cancel))!);
        Assert.True(entry.IsDryRun);
        Assert.Contains("writes are off", entry.Sentence);
    }

    [Fact]
    public async Task AnEditNoFileCanTakeAndAFileTheAlbumLacksAreRefusedBeforeAnythingIsRead()
    {
        var (library, albumId, _) = await AlbumOfThreeAsync(postgres);
        await using var _ = library;
        var writing = library.Get<ILibraryWriting>();

        await Assert.ThrowsAsync<TagEditRefusedException>(() => writing.WriteAlbumAsync(
            albumId, new AlbumEdit(Tags((TagField.Track, ["0"])), new Dictionary<string, TagSet>()), "chris", MusicScope.Everything, Cancel));
        await Assert.ThrowsAsync<TagEditRefusedException>(() => writing.PlanAlbumAsync(
            albumId, new AlbumEdit(TagSet.Empty, new Dictionary<string, TagSet> { ["so-nothing"] = Tags((TagField.Title, ["x"])) }), MusicScope.Everything, Cancel));
    }

    [Fact]
    public async Task APlanChangesNothingAndAScopeThatLacksTheAlbumFindsNone()
    {
        var (library, albumId, _) = await AlbumOfThreeAsync(postgres);
        await using var _ = library;
        var writing = library.Get<ILibraryWriting>();
        var edit = new AlbumEdit(Tags((TagField.Genre, ["Soul"])), new Dictionary<string, TagSet>());

        var plan = await writing.PlanAlbumAsync(albumId, edit, MusicScope.Everything, Cancel);

        Assert.Equal(3, plan!.Files.Count);
        Assert.Equal(["Jazz"], AtlTagsOf(Path1(library, "Miles/Kind/01.flac")).Get(TagField.Genre));
        Assert.Empty((await writing.GetHistoryAsync(albumId, MusicScope.Everything, Cancel))!);
        Assert.Null(await writing.PlanAlbumAsync(albumId, edit, new MusicScope([2]), Cancel));
        Assert.Null(await writing.WriteFileAsync("so-nothing", edit.Album, "chris", MusicScope.Everything, Cancel));
    }

    [Fact]
    public async Task AFileThatCannotBeWrittenIsRefusedByNameAndNeverTouchedAndLeavesNoStagedCopy()
    {
        var (library, albumId, _) = await AlbumOfThreeAsync(postgres);
        await using var _ = library;
        var broken = Path1(library, "Miles/Kind/02.flac");
        File.WriteAllText(broken, "not audio");

        var result = await library.Get<ILibraryWriting>().WriteAlbumAsync(
            albumId, new AlbumEdit(Tags((TagField.Genre, ["Soul"])), new Dictionary<string, TagSet>()), "chris", MusicScope.Everything, Cancel);

        Assert.Equal(WriteOutcome.Written, result!.Outcome);
        Assert.Equal(2, result.Plan.Files.Count);
        Assert.Single(result.Refused);
        Assert.Equal("not audio", File.ReadAllText(broken));
        Assert.Empty(Directory.EnumerateFiles(Path.GetDirectoryName(broken)!, ".fonoteca-*"));
    }

    [Fact]
    public async Task UndoToHereStepsBackThatEditAndEveryLaterOneAndNotTheEarlier()
    {
        var (library, albumId, _) = await AlbumOfThreeAsync(postgres);
        await using var _ = library;
        var writing = library.Get<ILibraryWriting>();
        var path = Path1(library, "Miles/Kind/01.flac");
        foreach (var genre in new[] { "Soul", "Blues", "Funk" })
        {
            await writing.WriteAlbumAsync(albumId, new AlbumEdit(Tags((TagField.Genre, [genre])), new Dictionary<string, TagSet>()), "chris", MusicScope.Everything, Cancel);
        }

        var history = (await writing.GetHistoryAsync(albumId, MusicScope.Everything, Cancel))!;
        var undo = await writing.UndoAsync(albumId, history[1].Id, MusicScope.Everything, Cancel);

        Assert.Equal([history[0].Id, history[1].Id], undo!.Undone);
        Assert.Null(undo.Stopped);
        Assert.Equal(["Soul"], AtlTagsOf(path).Get(TagField.Genre));
        var after = (await writing.GetHistoryAsync(albumId, MusicScope.Everything, Cancel))!;
        Assert.Equal([true, true, false], after.Select(entry => entry.IsUndone));
        Assert.Empty((await writing.UndoAsync(albumId, history[1].Id, MusicScope.Everything, Cancel))!.Undone);
    }

    [Fact]
    public async Task TheJournalFollowsTheSongAndNotThePathSoUndoReachesAFileThatWasMovedSince()
    {
        var (library, albumId, songIds) = await AlbumOfThreeAsync(postgres);
        await using var _ = library;
        var writing = library.Get<ILibraryWriting>();
        await writing.WriteFileAsync(songIds[0], Tags((TagField.Genre, ["Soul"])), "chris", MusicScope.Everything, Cancel);
        await library.ScanAsync();
        var folder = (await library.Get<ILibraryFiles>().FindFolderAsync(null, MusicScope.Everything, Cancel))!.Entries.Single();
        var kind = (await library.Get<ILibraryFiles>().FindFolderAsync(folder.Id, MusicScope.Everything, Cancel))!.Entries.Single(entry => entry.Name == "Kind");
        await library.Get<IFileManager>().RenameAsync(kind.Id!, "01.flac", "first.flac", "chris", MusicScope.Everything, Cancel);
        await library.ScanAsync();

        var history = (await writing.GetHistoryAsync(albumId, MusicScope.Everything, Cancel))!;
        Assert.Equal([JournalKind.Renamed, JournalKind.TagsWritten], history.Select(entry => entry.Kind));
        var undo = await writing.UndoAsync(albumId, history[1].Id, MusicScope.Everything, Cancel);
        await library.ScanAsync();

        Assert.Null(undo!.Stopped);
        Assert.Equal(2, undo.Undone.Count);
        Assert.Equal(["Jazz"], AtlTagsOf(Path1(library, "Miles/Kind/01.flac")).Get(TagField.Genre));
    }

    [Fact]
    public async Task UndoStopsAtAnEntryItCannotStepBackAndLeavesTheOlderOnesAlone()
    {
        var (library, albumId, songIds) = await AlbumOfThreeAsync(postgres);
        await using var _ = library;
        var writing = library.Get<ILibraryWriting>();
        await writing.WriteFileAsync(songIds[0], Tags((TagField.Genre, ["Soul"])), "chris", MusicScope.Everything, Cancel);
        library.FileWritesAllowed = false;

        var history = (await writing.GetHistoryAsync(albumId, MusicScope.Everything, Cancel))!;
        var undo = await writing.UndoAsync(albumId, history[0].Id, MusicScope.Everything, Cancel);

        Assert.Empty(undo!.Undone);
        Assert.Equal(history[0].Id, undo.Stopped!.EntryId);
        Assert.Equal(["Soul"], AtlTagsOf(Path1(library, "Miles/Kind/01.flac")).Get(TagField.Genre));
        Assert.False((await writing.GetHistoryAsync(albumId, MusicScope.Everything, Cancel))![0].IsUndone);
    }

    private static TagSet AtlTagsOf(string path) => AtlTags.Read(path);
}
