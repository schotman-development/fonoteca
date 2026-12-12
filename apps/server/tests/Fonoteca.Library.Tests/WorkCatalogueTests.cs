using Fonoteca.Library.Browsing;
using Fonoteca.Library.Catalogue;
using Fonoteca.Library.Works;

namespace Fonoteca.Library.Tests;

public sealed class WorkCatalogueTests(Postgres postgres)
{
    private const string WorkId = "11111111-2222-3333-4444-5555555555cd";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static async Task<TestLibrary> LibraryAsync(Postgres postgres)
    {
        var library = await TestLibrary.CreateAsync(postgres, roots: 2);
        library.Add(1, "Kingfish/Suite/01.flac", 200, "title=Part One", "album=Suite", "artist=Kingfish", "album_artist=Kingfish",
            "composer=Randy Newman", "lyricist=Paul Williams", "work=Kingfish Suite", "date=1998");
        library.Add(1, "Kingfish/Suite/02.flac", 210, "title=Part Two", "album=Suite", "artist=Kingfish", "album_artist=Kingfish",
            "composer=Randy Newman", "work=KINGFISH SUITE");
        library.Add(1, "Other/Live/01.flac", 220, "title=Part One Live", "album=Live", "artist=Other", "album_artist=Other",
            "composer=Randy Newman", "work=Kingfish Suite", "date=2005");
        library.Add(1, "Kenton/Symphony/01.flac", 300, "title=Allegro", "album=Symphony", "artist=Kenton", "album_artist=Kenton",
            "composer=Lee Morgan", "work=Symphony No. 5", $"musicbrainz_workid={WorkId}");
        library.Add(1, "Kenton/Plain/01.flac", 310, "title=Autumn Leaves", "album=Plain", "artist=Kenton", "album_artist=Kenton",
            "composer=Lee Morgan", "work=Autumn Leaves");
        library.Add(2, "Hid/Hidden/01.flac", 400, "title=Hidden", "album=Hidden", "artist=Hid", "album_artist=Hid",
            "composer=Somebody Else", "work=Hidden Work");
        await library.ScanAsync();
        return library;
    }

    [Fact]
    public async Task AWorkIsOneWhateverTheCaseOfItsNameAndCountsItsSongsWithinTheScope()
    {
        await using var library = await LibraryAsync(postgres);
        var works = library.Get<ILibraryWorks>();

        var page = await works.GetListAsync(new WorkListQuery(new MusicScope([1])), Cancel);

        Assert.Equal(["Autumn Leaves", "Kingfish Suite", "Symphony No. 5"], page.Items.Select(work => work.Title));
        Assert.Equal(3, page.Total);
        var kingfish = page.Items.Single(work => work.Title == "Kingfish Suite");
        Assert.Equal(3, kingfish.RecordingCount);
        Assert.Equal(["Randy Newman", "Paul Williams"], kingfish.Writers);
        Assert.Null(kingfish.MusicBrainzId);
        Assert.Equal(WorkId, page.Items.Single(work => work.Title == "Symphony No. 5").MusicBrainzId);
    }

    [Fact]
    public async Task AWorkStatesAKindOnlyWhereItsTitleDoes()
    {
        await using var library = await LibraryAsync(postgres);

        var page = await library.Get<ILibraryWorks>().GetListAsync(new WorkListQuery(MusicScope.Everything), Cancel);

        Assert.Equal("Suite", page.Items.Single(work => work.Title == "Kingfish Suite").Kind);
        Assert.Equal("Symphony", page.Items.Single(work => work.Title == "Symphony No. 5").Kind);
        Assert.Null(page.Items.Single(work => work.Title == "Autumn Leaves").Kind);
    }

    [Fact]
    public async Task TheWorksListIsSearchedByTitleOrWriterSortedAndPaged()
    {
        await using var library = await LibraryAsync(postgres);
        var works = library.Get<ILibraryWorks>();
        var scope = new MusicScope([1]);

        var byWriter = await works.GetListAsync(new WorkListQuery(scope) { Text = "lee morgan" }, Cancel);
        var byLyricist = await works.GetListAsync(new WorkListQuery(scope) { Text = "paul williams" }, Cancel);
        var byRecordings = await works.GetListAsync(new WorkListQuery(scope) { Sort = WorkSort.MostRecordings }, Cancel);
        var second = await works.GetListAsync(new WorkListQuery(scope) { Offset = 1, Count = 1 }, Cancel);

        Assert.Equal(["Autumn Leaves", "Symphony No. 5"], byWriter.Items.Select(work => work.Title));
        Assert.Equal(["Kingfish Suite"], byLyricist.Items.Select(work => work.Title));
        Assert.Equal("Kingfish Suite", byRecordings.Items[0].Title);
        Assert.Equal(["Kingfish Suite"], second.Items.Select(work => work.Title));
        Assert.Equal(3, second.Total);
    }

    [Fact]
    public async Task AWorkNamedOnlyInAFolderOutsideTheScopeDoesNotExistForIt()
    {
        await using var library = await LibraryAsync(postgres);
        var works = library.Get<ILibraryWorks>();
        var hidden = (await works.GetListAsync(new WorkListQuery(MusicScope.Everything) { Text = "hidden" }, Cancel)).Items.Single();

        var within = await works.GetListAsync(new WorkListQuery(new MusicScope([1])) { Text = "hidden" }, Cancel);

        Assert.Empty(within.Items);
        Assert.Null(await works.FindAsync(hidden.Id, new MusicScope([1]), Cancel));
        Assert.NotNull(await works.FindAsync(hidden.Id, new MusicScope([2]), Cancel));
    }

    [Fact]
    public async Task AWorkOpensWithItsCreditsAndEveryRecordingOldestFirstAndUndatedLast()
    {
        await using var library = await LibraryAsync(postgres);
        var works = library.Get<ILibraryWorks>();
        var id = (await works.GetListAsync(new WorkListQuery(MusicScope.Everything) { Text = "kingfish" }, Cancel)).Items.Single().Id;

        var record = (await works.FindAsync(id, MusicScope.Everything, Cancel))!;

        Assert.Equal([("Composer", "Randy Newman"), ("Lyricist", "Paul Williams")], record.Credits.Select(credit => (credit.Role, credit.Name)));
        Assert.Equal(["Part One", "Part One Live", "Part Two"], record.Recordings.Select(recording => recording.Title));
        Assert.Equal(["Suite", "Live", "Suite"], record.Recordings.Select(recording => recording.Album));
        Assert.Equal(["Kingfish", "Other", "Kingfish"], record.Recordings.Select(recording => recording.Performer));
        Assert.All(record.Recordings, recording => Assert.StartsWith("FLAC", recording.Format, StringComparison.Ordinal));
        Assert.Null(await works.FindAsync("wk-nothing", MusicScope.Everything, Cancel));
    }

    [Fact]
    public async Task ComposersAreTheArtistsAComposerTagNamesWithTheirWorksAndAlbumsCounted()
    {
        await using var library = await LibraryAsync(postgres);
        var composers = library.Get<ILibraryComposers>();

        var page = await composers.GetListAsync(new ComposerListQuery(new MusicScope([1]), []), Cancel);

        Assert.Equal(["Lee Morgan", "Randy Newman"], page.Items.Select(composer => composer.Name));
        var newman = page.Items.Single(composer => composer.Name == "Randy Newman");
        Assert.Equal((1, 2), (newman.WorkCount, newman.AlbumCount));
        Assert.Equal((2, 2), (page.Items[0].WorkCount, page.Items[0].AlbumCount));
        Assert.Null(newman.Born);
    }

    [Fact]
    public async Task ComposersAreFilteredByFollowAndTextAndSortedByAlbums()
    {
        await using var library = await LibraryAsync(postgres);
        var composers = library.Get<ILibraryComposers>();
        var scope = new MusicScope([1]);

        var following = await composers.GetListAsync(new ComposerListQuery(scope, ["RANDY NEWMAN"]) { Show = ComposerShow.Following }, Cancel);
        var searched = await composers.GetListAsync(new ComposerListQuery(scope, []) { Text = "morgan" }, Cancel);
        var byAlbums = await composers.GetListAsync(new ComposerListQuery(scope, []) { Sort = ComposerSort.MostAlbums }, Cancel);

        Assert.Equal(["Randy Newman"], following.Items.Select(composer => composer.Name));
        Assert.Equal(["Lee Morgan"], searched.Items.Select(composer => composer.Name));
        Assert.Equal(["Lee Morgan", "Randy Newman"], byAlbums.Items.Select(composer => composer.Name));
        Assert.DoesNotContain("Somebody Else", (await composers.GetListAsync(new ComposerListQuery(scope, []), Cancel)).Items.Select(composer => composer.Name));
    }

    [Fact]
    public async Task AComposerOpensWithTheirWorksAndAlbumsAndOnlyWhereTheScopeHoldsASongOfThem()
    {
        await using var library = await LibraryAsync(postgres);
        var composers = library.Get<ILibraryComposers>();
        var id = (await composers.GetListAsync(new ComposerListQuery(MusicScope.Everything, []) { Text = "newman" }, Cancel)).Items.Single().Id;
        var hiddenId = (await composers.GetListAsync(new ComposerListQuery(MusicScope.Everything, []) { Text = "somebody" }, Cancel)).Items.Single().Id;

        var record = (await composers.FindAsync(id, MusicScope.Everything, Cancel))!;

        Assert.Equal("Randy Newman", record.Entry.Name);
        Assert.Equal(["Kingfish Suite"], record.Works.Select(work => work.Title));
        Assert.Equal(["Live", "Suite"], record.Albums.Select(album => album.Name).Order());
        Assert.Null(await composers.FindAsync(hiddenId, new MusicScope([1]), Cancel));
        Assert.Null(await composers.FindAsync("ar-nothing", MusicScope.Everything, Cancel));
    }
}
