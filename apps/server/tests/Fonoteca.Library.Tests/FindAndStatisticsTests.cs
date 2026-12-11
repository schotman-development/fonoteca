using Fonoteca.Library.Browsing;
using Fonoteca.Library.Catalogue;
using Fonoteca.Library.Statistics;

namespace Fonoteca.Library.Tests;

public sealed class FindAndStatisticsTests(Postgres postgres)
{
    private const string Release = "11111111-2222-3333-4444-5555555555ab";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static async Task<TestLibrary> LibraryAsync(Postgres postgres)
    {
        var library = await TestLibrary.CreateAsync(postgres, roots: 2);
        library.Add(1, "King/Kingfish/01.flac", 200, "title=Kingfish", "album=Kingfish", "artist=Kingfish", "album_artist=Kingfish",
            "composer=Randy Newman", "work=Kingfish Suite", "genre=Rock", "label=Warner", $"musicbrainz_albumid={Release}");
        library.Add(1, "King/Kingfish/02.flac", 210, "title=Other Song", "album=Kingfish", "artist=Kingfish", "album_artist=Kingfish",
            "composer=Randy Newman", "work=Kingfish Suite", "genre=Rock", "label=Warner", $"musicbrainz_albumid={Release}");
        library.Add(1, "Stan/Easy Go/01.mp3", 300, "title=Kingfish Blues", "album=Easy Go", "artist=Stan Kenton", "album_artist=Stan Kenton",
            "composer=Lee Morgan");
        library.Add(2, "Hidden/Album/01.flac", 400, "title=Kingfish Secret", "album=Hidden", "artist=Hid", "album_artist=Hid",
            "composer=Somebody Else", "work=Hidden Work");
        await library.ScanAsync();
        return library;
    }

    [Fact]
    public async Task OneSearchReturnsTypedResultsRankedByHowWellTheTitleAnswersThenByKind()
    {
        await using var library = await LibraryAsync(postgres);
        var find = library.Get<ILibraryFind>();

        var hits = await find.SearchAsync(new FindQuery("kingfish", null, 0, 50, new MusicScope([1])), Cancel);

        Assert.Equal(
            [
                (SearchKind.Artist, "Kingfish"),
                (SearchKind.Album, "Kingfish"),
                (SearchKind.Song, "Kingfish"),
                (SearchKind.Song, "Kingfish Blues"),
                (SearchKind.Work, "Kingfish Suite"),
                (SearchKind.Song, "Other Song"),
            ],
            hits.Select(hit => (hit.Kind, hit.Title)));
        var album = hits.Single(hit => hit.Kind == SearchKind.Album);
        Assert.Equal("Kingfish", album.Artist);
        Assert.Equal(2, album.Count);
        Assert.Equal(Release, album.MusicBrainzId);
        var work = hits.Single(hit => hit.Kind == SearchKind.Work);
        Assert.Equal("Randy Newman", work.Artist);
        Assert.Null(work.Id);
        Assert.Equal(2, work.Count);
    }

    [Fact]
    public async Task AKindFilterAndAPageNarrowTheResultsAndAScopeHidesWhatLiesOutsideIt()
    {
        await using var library = await LibraryAsync(postgres);
        var find = library.Get<ILibraryFind>();

        var songs = await find.SearchAsync(new FindQuery("kingfish", [SearchKind.Song], 0, 50, MusicScope.Everything), Cancel);
        var second = await find.SearchAsync(new FindQuery("kingfish", [SearchKind.Song], 1, 1, MusicScope.Everything), Cancel);
        var inRoot2 = await find.SearchAsync(new FindQuery("hidden", null, 0, 50, new MusicScope([2])), Cancel);
        var outside = await find.SearchAsync(new FindQuery("hidden", null, 0, 50, new MusicScope([1])), Cancel);

        Assert.Equal(4, songs.Count);
        Assert.Equal([songs[1].Id], second.Select(hit => hit.Id));
        Assert.Contains(inRoot2, hit => hit is { Kind: SearchKind.Work, Title: "Hidden Work" });
        Assert.Empty(outside);
    }

    [Fact]
    public async Task AWorkIsFoundByItsComposerToo()
    {
        await using var library = await LibraryAsync(postgres);

        var hits = await library.Get<ILibraryFind>().SearchAsync(new FindQuery("newman suite", [SearchKind.Work], 0, 10, MusicScope.Everything), Cancel);

        Assert.Equal("Kingfish Suite", Assert.Single(hits).Title);
    }

    [Fact]
    public async Task HomeCountsAlbumsSongsWorksComposersBytesQualityAndHealthWithinTheScope()
    {
        await using var library = await LibraryAsync(postgres);
        library.Add(1, "Loose/Folder/01.flac", 500, "title=Loose");
        await library.ScanAsync();
        var statistics = library.Get<ILibraryStatistics>();

        var figures = await statistics.GetAsync(new MusicScope([1]), Cancel);

        Assert.Equal(2, figures.AlbumArtists);
        Assert.Equal(2, figures.Albums);
        Assert.Equal(4, figures.Songs);
        Assert.Equal(1, figures.Works);
        Assert.Equal(2, figures.Composers);
        Assert.True(figures.Bytes > 0);
        Assert.Equal(1, figures.UntaggedFolders);
        Assert.Equal(new QualitySplit(0, 1, 1), figures.Quality);
        Assert.Equal(figures.Albums, figures.Quality.HiRes + figures.Quality.CdQuality + figures.Quality.Lossy);
        Assert.Equal(new HealthCount(1, 2), figures.Health.MusicBrainz);
        Assert.Equal(new HealthCount(1, 2), figures.Health.TagsComplete);
        Assert.Equal(new HealthCount(0, 2), figures.Health.Cover);
        var everything = await statistics.GetAsync(MusicScope.Everything, Cancel);
        Assert.Equal(3, everything.Albums);
        Assert.Equal(2, everything.Works);
        Assert.Equal(3, everything.Composers);
        Assert.Equal(0, (await statistics.GetAsync(new MusicScope([]), Cancel)).Songs);
    }
}
