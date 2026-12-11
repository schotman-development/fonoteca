using Fonoteca.Kernel.Events;
using Fonoteca.Library.Browsing;
using Fonoteca.Library.Catalogue;
using Fonoteca.Library.Quality.Integrity;
using Fonoteca.Library.Scan;
using Fonoteca.Library.Writing;

namespace Fonoteca.Library.Tests;

public sealed class EventsTests(Postgres postgres)
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static async Task<(TestLibrary Library, string AlbumId)> AlbumAsync(Postgres postgres)
    {
        var library = await TestLibrary.CreateAsync(postgres);
        library.Add(1, "Miles/Kind/01.flac", 220, "title=So What", "album=Kind", "artist=Miles", "track=1", "genre=Jazz");
        library.Add(1, "Miles/Kind/02.flac", 230, "title=Blue", "album=Kind", "artist=Miles", "track=2", "genre=Jazz");
        await library.ScanAsync();
        var album = (await library.Get<ILibraryAlbums>().GetListAsync(new AlbumListQuery(MusicScope.Everything), Cancel)).Items.Single();
        return (library, album.Id);
    }

    [Theory]
    [InlineData(9878, 0, 0, "Scanned the library: 9,878 files, nothing changed")]
    [InlineData(30, 2, 0, "Scanned the library: 30 files, 2 new")]
    [InlineData(30, 0, 1, "Scanned the library: 30 files, 1 gone")]
    [InlineData(30, 3, 4, "Scanned the library: 30 files, 3 new, 4 gone")]
    public void AScanIsSaidWithItsCountsAndSaysNothingChangedWhereNothingDid(int files, int added, int removed, string sentence) =>
        Assert.Equal(sentence, ScanSummary.Sentence(files, added, removed));

    [Fact]
    public async Task EveryScanSaysWhatItFoundAndASecondOneOverTheSameFilesSaysNothingChanged()
    {
        var (library, _) = await AlbumAsync(postgres);
        await using var _ = library;
        library.Add(1, "Miles/Kind/03.flac", 240, "title=Flamenco", "album=Kind", "artist=Miles", "track=3");

        await library.ScanAsync();
        await library.ScanAsync();

        var scans = library.Told.Where(each => each.Source == "Library.Scan").ToList();
        Assert.Equal(["Scanned the library: 2 files, 2 new", "Scanned the library: 3 files, 1 new", "Scanned the library: 3 files, nothing changed"], scans.Select(each => each.Sentence));
        Assert.Equal(1, scans[1].Counts["added"]);
    }

    [Fact]
    public async Task AProbeRunSaysHowManyFilesItCheckedAndAnIdleOneSaysNothing()
    {
        var (library, _) = await AlbumAsync(postgres);
        await using var _ = library;
        var integrity = (LibraryIntegrity)library.Get<ILibraryIntegrity>();

        await integrity.RunAsync();
        await integrity.RunAsync();

        var told = Assert.Single(library.Told, each => each.Source == "Library.Probe");
        Assert.Equal("Checked 2 files: none damaged", told.Sentence);
    }

    [Fact]
    public async Task ATagWriteIsToldAboutItsAlbumWithAnUndoAndADryRunOffersNoUndo()
    {
        var (library, albumId) = await AlbumAsync(postgres);
        await using var _ = library;
        var writing = library.Get<ILibraryWriting>();
        var edit = new AlbumEdit(new TagSet(new Dictionary<TagField, IReadOnlyList<string>> { [TagField.Genre] = ["Modal Jazz"] }), new Dictionary<string, TagSet>());

        var written = await writing.WriteAlbumAsync(albumId, edit, "chris", MusicScope.Everything, Cancel);
        library.FileWritesAllowed = false;
        var edit2 = new AlbumEdit(new TagSet(new Dictionary<TagField, IReadOnlyList<string>> { [TagField.Label] = ["Columbia"] }), new Dictionary<string, TagSet>());
        await writing.WriteAlbumAsync(albumId, edit2, "chris", MusicScope.Everything, Cancel);

        var events = library.Told.Where(each => each.Source == "Library").ToList();
        Assert.Equal(2, events.Count);
        Assert.Equal(new EventScope(EventScopeKind.Album, albumId), events[0].Scope);
        Assert.Equal(FollowUpKind.Undo, events[0].FollowUp!.Kind);
        Assert.Equal([written!.EntryId!.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)], events[0].FollowUp!.TargetIds);
        Assert.Null(events[1].FollowUp);
    }

    [Fact]
    public async Task UndoingAnEventStepsItsChangeBackOnceAndASecondPressIsAlreadyUndone()
    {
        var (library, albumId) = await AlbumAsync(postgres);
        await using var _ = library;
        var edit = new AlbumEdit(new TagSet(new Dictionary<TagField, IReadOnlyList<string>> { [TagField.Genre] = ["Modal Jazz"] }), new Dictionary<string, TagSet>());
        await library.Get<ILibraryWriting>().WriteAlbumAsync(albumId, edit, "chris", MusicScope.Everything, Cancel);
        var told = library.Told.Single(each => each.Source == "Library");
        var undo = library.Get<IEnumerable<IEventUndo>>().Single(each => each.Source == "Library");
        var event1 = new LibraryEvent("e1", DateTimeOffset.UtcNow, told.Sentence, told.Counts, told.FollowUp, told.Scope, told.Source);

        var first = await undo.UndoAsync(event1, Cancel);
        var second = await undo.UndoAsync(event1, Cancel);

        Assert.Equal(UndoOutcome.Undone, first.Outcome);
        Assert.Equal(UndoOutcome.AlreadyUndone, second.Outcome);
        Assert.Equal(["Jazz"], AtlTags.Read(Path.Combine(library.Root(1), "Miles/Kind/01.flac")).Get(TagField.Genre));
    }

    [Fact]
    public async Task AnEventWhoseChangeIsNotInTheHistoryIsRefusedNotUndone()
    {
        var (library, _) = await AlbumAsync(postgres);
        await using var _ = library;
        var undo = library.Get<IEnumerable<IEventUndo>>().Single(each => each.Source == "Library");
        var gone = new LibraryEvent("e", DateTimeOffset.UtcNow, "x", new Dictionary<string, long>(), new FollowUp(FollowUpKind.Undo, ["999"]));

        Assert.Equal(UndoOutcome.Refused, (await undo.UndoAsync(gone, Cancel)).Outcome);
    }
}
