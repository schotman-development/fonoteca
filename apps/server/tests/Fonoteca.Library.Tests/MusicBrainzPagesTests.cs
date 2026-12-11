using Fonoteca.Library.Browsing;
using Fonoteca.Library.Catalogue;
using Fonoteca.Library.Catalogue.MusicBrainz;
using Fonoteca.Sdk.MusicBrainz;

namespace Fonoteca.Library.Tests;

public sealed class MusicBrainzPagesTests(Postgres postgres)
{
    private const string ArtistId = "b10bbbfc-cf9e-42e0-be17-e2c3e1d2600d";
    private const string ReleaseId = "11111111-2222-3333-4444-5555555555ab";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static MusicBrainzReleaseGroup Group(string title, string? primary, string? date, params string[] secondary) =>
        new(Guid.NewGuid(), title, primary, secondary, date);

    private static MusicBrainzArtist Artist(params MusicBrainzReleaseGroup[] groups) =>
        new(Guid.Parse(ArtistId), "Miles Davis", "Davis, Miles", "Person", null, "US", "United States", "1926-05-26", "1991-09-28", true,
            [new MusicBrainzAlias("Miles Dewey Davis III", null, null, null, true)],
            [new MusicBrainzLink("official homepage", "https://milesdavis.com"), new MusicBrainzLink("discogs", "https://discogs.com/x"), new MusicBrainzLink("strange", "https://x.example")],
            [new MusicBrainzArtistRelation("member of band", "forward", Guid.NewGuid(), "The Quintet", "1955", "1960")],
            groups);

    private static async Task<(TestLibrary Library, LibraryMusicBrainz Pages, FakeMusicBrainz Fake)> StartAsync(Postgres postgres, bool withIds = true)
    {
        var library = await TestLibrary.CreateAsync(postgres, roots: 2);
        var ids = withIds ? new[] { $"musicbrainz_artistid={ArtistId}", $"musicbrainz_albumid={ReleaseId}" } : [];
        library.Add(1, "Miles/Kind of Blue/01.flac", 200, ["title=So What", "album=Kind of Blue", "artist=Miles Davis", "album_artist=Miles Davis", "label=Columbia", "date=1959", .. ids]);
        library.Add(1, "Miles/Kind of Blue/02.flac", 210, ["title=Freddie", "album=Kind of Blue", "artist=Miles Davis", "album_artist=Miles Davis", .. ids]);
        library.Add(2, "Hid/Album/01.flac", 300, "title=Hidden", "album=Album", "artist=Hid", "album_artist=Hid");
        await library.ScanAsync();
        var fake = new FakeMusicBrainz();
        return (library, new LibraryMusicBrainz(library.Get<ILibraryCatalogue>(), fake), fake);
    }

    private static async Task<string> ArtistOfAsync(TestLibrary library, string name) =>
        (await library.Get<ILibraryArtists>().GetListAsync(new ArtistListQuery(MusicScope.Everything, []) { Text = name }, Cancel)).Items.Single().Artist.Id;

    [Fact]
    public void ReleaseGroupsAreGroupedByKindHeldByFoldedTitleAndWantedOnlyWhenNotHeld()
    {
        var held = new[] { new AlbumSummary { Id = "al-1", Name = "Kind of Blue", SongCount = 9, Duration = TimeSpan.Zero, Added = DateTimeOffset.UnixEpoch } };

        var groups = Discography.Group(
            [
                Group("Bitches Brew", "Album", "1970-03-30"),
                Group("KIND OF BLUE", "Album", "1959-08-17"),
                Group("Kind of Blue", "Album", "1959-08-17", "Compilation"),
                Group("Round About Midnight", "Album", "1957"),
                Group("Miles Ahead", "Album", "1957", "Live"),
                Group("Walkin'", "Single", "1954"),
                Group("In a Silent Way", "EP", null),
                Group("Mystery", null, null),
            ],
            held,
            ["bitches brew", "Kind of Blue"]);

        Assert.Equal(["Album", "EP", "Single", "Live", "Compilation", "Other"], groups.Select(group => group.Kind));
        var albums = groups[0];
        Assert.Equal(3, albums.Total);
        Assert.Equal(1, albums.InLibrary);
        Assert.Equal(["KIND OF BLUE", "Bitches Brew", "Round About Midnight"], albums.Releases.Select(row => row.Title));
        Assert.Equal("al-1", albums.Releases[0].AlbumId);
        Assert.True(albums.Releases[0].IsHeld);
        Assert.False(albums.Releases[0].IsWanted);
        Assert.True(albums.Releases[1].IsWanted);
        Assert.False(albums.Releases[2].IsWanted);
        Assert.Equal(1970, albums.Releases[1].Year);
        Assert.Null(groups[1].Releases[0].Year);
        Assert.Equal("Compilation", groups[4].Kind);
        Assert.True(groups[4].Releases[0].IsHeld);
    }

    [Fact]
    public async Task AnArtistTheFilesGiveAnIdIsAskedAboutAndItsFactsAreAnswered()
    {
        var (library, pages, fake) = await StartAsync(postgres);
        await using var _ = library;
        fake.Artist = Artist();

        var answer = (await pages.FindArtistFactsAsync(await ArtistOfAsync(library, "miles"), MusicScope.Everything, Cancel))!;

        Assert.Equal(MusicBrainzState.Known, answer.State);
        Assert.Equal(ArtistId, answer.MusicBrainzId);
        var facts = answer.Facts!;
        Assert.Equal("Person", facts.Type);
        Assert.Equal("United States", facts.Area);
        Assert.Equal("1926-05-26", facts.Begin);
        Assert.Equal(["Miles Dewey Davis III"], facts.Aliases);
        Assert.Equal(["Official", "Databases", "Other"], facts.Links.Select(link => link.Kind));
        var members = Assert.Single(facts.Relationships);
        Assert.Equal("Member of", members.Label);
        Assert.Equal("The Quintet", Assert.Single(members.Entries).Name);
        Assert.Equal(Guid.Parse(ArtistId), fake.Asked);
    }

    [Fact]
    public async Task AnArtistWithNoIdIsNotAskedAboutAndAnUnreachableMusicBrainzIsAnAnswerNotAnError()
    {
        var (library, pages, fake) = await StartAsync(postgres, withIds: false);
        await using var _ = library;
        var miles = await ArtistOfAsync(library, "miles");

        var none = (await pages.FindArtistFactsAsync(miles, MusicScope.Everything, Cancel))!;
        fake.Unreachable = true;
        var withId = await StartAsync(postgres);
        await using var __ = withId.Library;
        withId.Fake.Unreachable = true;
        var down = (await withId.Pages.FindArtistFactsAsync(await ArtistOfAsync(withId.Library, "miles"), MusicScope.Everything, Cancel))!;
        var discography = (await withId.Pages.FindDiscographyAsync(await ArtistOfAsync(withId.Library, "miles"), MusicScope.Everything, [], Cancel))!;

        Assert.Equal(MusicBrainzState.NoId, none.State);
        Assert.Null(none.Facts);
        Assert.Null(fake.Asked);
        Assert.Equal(MusicBrainzState.Unavailable, down.State);
        Assert.Equal(MusicBrainzState.Unavailable, discography.State);
        Assert.Empty(discography.Groups);
    }

    [Fact]
    public async Task NothingIsAnsweredForAnArtistOrAlbumOutsideTheScope()
    {
        var (library, pages, fake) = await StartAsync(postgres);
        await using var _ = library;
        fake.Artist = Artist();
        var hidden = await ArtistOfAsync(library, "hid");

        Assert.Null(await pages.FindArtistFactsAsync(hidden, new MusicScope([1]), Cancel));
        Assert.Null(await pages.FindDiscographyAsync(hidden, new MusicScope([1]), [], Cancel));
        Assert.Null(await pages.FindEditionsAsync("al-nothing", MusicScope.Everything, Cancel));
        Assert.Null(fake.Asked);
    }

    [Fact]
    public async Task TheDiscographyMarksWhatTheLibraryHoldsAndWhatIsWanted()
    {
        var (library, pages, fake) = await StartAsync(postgres);
        await using var _ = library;
        fake.Artist = Artist(Group("Kind of Blue", "Album", "1959"), Group("Sketches of Spain", "Album", "1960"), Group("Porgy and Bess", "Album", "1959"));

        var answer = (await pages.FindDiscographyAsync(await ArtistOfAsync(library, "miles"), MusicScope.Everything, [new WantedRelease("MILES DAVIS", "sketches of spain"), new WantedRelease("Somebody Else", "Porgy and Bess")], Cancel))!;

        var rows = Assert.Single(answer.Groups).Releases;
        Assert.Equal(["Kind of Blue", "Sketches of Spain", "Porgy and Bess"], rows.Select(row => row.Title));
        Assert.Equal([true, false, false], rows.Select(row => row.IsHeld));
        Assert.Equal([false, true, false], rows.Select(row => row.IsWanted));
    }

    [Fact]
    public async Task TheHeldEditionIsToldFromTheTagsAndMusicBrainzsReleaseAndOtherEditionsAreSaidToBeUnknown()
    {
        var (library, pages, fake) = await StartAsync(postgres);
        await using var _ = library;
        fake.Release = new MusicBrainzRelease(Guid.Parse(ReleaseId), "Kind of Blue", null, null, "Miles Davis", "Official", "2022-01-01", "XW", "0123456789012",
            [new MusicBrainzMedium(1, "CD", null, [Track(1), Track(2), Track(3)]), new MusicBrainzMedium(2, "CD", null, [Track(1)])]);
        var album = (await library.Get<ILibraryAlbums>().GetListAsync(new AlbumListQuery(MusicScope.Everything) { Text = "kind of blue" }, Cancel)).Items.Single();

        var answer = (await pages.FindEditionsAsync(album.Id, MusicScope.Everything, Cancel))!;

        Assert.Equal(MusicBrainzState.Known, answer.State);
        Assert.False(answer.OtherEditionsKnown);
        var edition = Assert.Single(answer.Editions);
        Assert.True(edition.IsHeld);
        Assert.Equal("2022-01-01", edition.Date);
        Assert.Equal(["Columbia"], edition.Labels);
        Assert.Equal("XW", edition.Country);
        Assert.Equal("2 × CD", edition.Medium);
        Assert.Equal(4, edition.TrackCount);
        Assert.Equal(2, edition.HeldCount);
        Assert.Equal(ReleaseId, edition.ReleaseId);
    }

    [Fact]
    public async Task AnAlbumWithoutAReleaseIdIsToldFromItsTagsAlone()
    {
        var (library, pages, fake) = await StartAsync(postgres, withIds: false);
        await using var _ = library;
        var album = (await library.Get<ILibraryAlbums>().GetListAsync(new AlbumListQuery(MusicScope.Everything) { Text = "kind of blue" }, Cancel)).Items.Single();

        var answer = (await pages.FindEditionsAsync(album.Id, MusicScope.Everything, Cancel))!;

        Assert.Equal(MusicBrainzState.NoId, answer.State);
        Assert.Equal("1959", Assert.Single(answer.Editions).Date);
        Assert.Null(answer.Editions[0].TrackCount);
        Assert.Null(fake.AskedRelease);
    }

    [Theory]
    [InlineData(new[] { "CD" }, "CD")]
    [InlineData(new[] { "CD", "CD" }, "2 × CD")]
    [InlineData(new[] { "CD", "DVD-Video" }, "CD, DVD-Video")]
    [InlineData(new[] { "" }, "Medium")]
    public void MediaAreWrittenAsAPersonWritesThem(string[] formats, string expected) =>
        Assert.Equal(expected, MediumText.Of([.. formats.Select((format, index) => new MusicBrainzMedium(index + 1, format, null, []))]));

    private static MusicBrainzTrack Track(int position) => new(position, null, "T" + position, 1000, null);

    private sealed class FakeMusicBrainz : IMusicBrainz
    {
        public MusicBrainzArtist? Artist { get; set; }
        public MusicBrainzRelease? Release { get; set; }
        public bool Unreachable { get; set; }
        public Guid? Asked { get; private set; }
        public Guid? AskedRelease { get; private set; }

        public Task<MusicBrainzArtist?> FindArtistAsync(Guid artistId, CancellationToken cancellationToken)
        {
            Asked = artistId;
            return Unreachable ? throw new MusicBrainzUnavailableException("down") : Task.FromResult(Artist);
        }

        public Dictionary<Guid, KeptArtist> Kept { get; } = [];
        public List<Guid> AskedAgain { get; } = [];

        public Task<KeptArtist?> FindKeptArtistAsync(Guid artistId, CancellationToken cancellationToken) =>
            Task.FromResult(Kept.GetValueOrDefault(artistId));

        public Task<MusicBrainzArtist?> AskArtistAgainAsync(Guid artistId, CancellationToken cancellationToken)
        {
            AskedAgain.Add(artistId);
            return Unreachable ? throw new MusicBrainzUnavailableException("down") : Task.FromResult(Artist);
        }

        public Task<MusicBrainzRelease?> FindReleaseAsync(Guid releaseId, CancellationToken cancellationToken)
        {
            AskedRelease = releaseId;
            return Unreachable ? throw new MusicBrainzUnavailableException("down") : Task.FromResult(Release);
        }

        public Task<MusicBrainzWork?> FindWorkAsync(Guid workId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<MusicBrainzReleaseHit>> SearchReleasesAsync(string query, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
