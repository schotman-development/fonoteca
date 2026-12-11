using Fonoteca.Library.Browsing;
using Fonoteca.Library.Catalogue;
using Fonoteca.Library.Catalogue.MusicBrainz;
using Fonoteca.Sdk.MusicBrainz;

namespace Fonoteca.Library.Tests;

public sealed class ReleaseCalendarTests(Postgres postgres)
{
    private static readonly DateOnly Today = new(2026, 12, 10);
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly From = new(2026, 11, 12);
    private static readonly DateOnly To = new(2027, 6, 10);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static MusicBrainzReleaseGroup Group(string title, string? primary, string? date, params string[] secondary) =>
        new(Guid.NewGuid(), title, primary, secondary, date);

    [Fact]
    public void OnlyDatedReleasesOfTheSixKindsInsideTheSpanAreOnTheCalendar()
    {
        var onIt = ReleaseCalendar.OnTheCalendar(
            [
                Group("First day", "Album", "2026-11-12"),
                Group("Last day", "EP", "2027-06-10"),
                Group("Day before", "Single", "2026-11-11"),
                Group("Day after", "Single", "2027-06-11"),
                Group("Month only", "Album", "2026-12"),
                Group("Year only", "Album", "2026"),
                Group("Undated", "Album", null),
                Group("A remix", "Album", "2026-12-01", "Remix"),
                Group("Broadcast", "Broadcast", "2026-12-01"),
                Group("Score", "Album", "2026-12-02", "Soundtrack"),
                Group("Concert", "Album", "2026-12-03", "Live"),
                Group("Best of", "Album", "2026-12-04", "Compilation"),
            ],
            From,
            To).ToList();

        Assert.Equal(
            [("First day", "Album"), ("Last day", "EP"), ("Score", "Soundtrack"), ("Concert", "Live"), ("Best of", "Compilation")],
            onIt.Select(each => (each.Group.Title, each.Kind)).OrderBy(each => each.Title == "First day" ? 0 : each.Title == "Last day" ? 1 : 2));
        Assert.Equal(5, onIt.Count);
    }

    [Theory]
    [InlineData("2026-12-04", 2026, 12, 4)]
    [InlineData("2026-12", 0, 0, 0)]
    [InlineData("2026", 0, 0, 0)]
    [InlineData("2026-13-40", 0, 0, 0)]
    [InlineData(null, 0, 0, 0)]
    public void OnlyAFullDateIsADay(string? stated, int year, int month, int day) =>
        Assert.Equal(year == 0 ? null : new DateOnly(year, month, day), ReleaseCalendar.FullDate(stated));

    [Fact]
    public void RelationsAreGroupedByTheWordingOfTheirDirectionWithQualifiersAndLabelsAmongThem()
    {
        var band = Guid.NewGuid();
        var groups = ArtistRelationships.Group(
            [
                new MusicBrainzArtistRelation("member of band", "forward", band, "Bloodline", "1991", "1996", ["guitar", "original"]),
                new MusicBrainzArtistRelation("member of band", "forward", Guid.NewGuid(), "Black Country Communion", "2009", "2013", ["electric guitar"]),
                new MusicBrainzArtistRelation("member of band", "backward", Guid.NewGuid(), "A Bandmate", null, null),
                new MusicBrainzArtistRelation("vocal", "backward", Guid.NewGuid(), "Doug Henthorn", null, null, ["lead vocals"]),
                new MusicBrainzArtistRelation("tribute", "forward", Guid.NewGuid(), "Somebody", null, null),
            ],
            [new MusicBrainzLabelRelation("founder", "forward", Guid.NewGuid(), "Journeyman Records", "2008", null)]);

        Assert.Equal(["Member of", "Members", "Vocals by", "Founded", "Tribute"], groups.Select(group => group.Label));
        var memberOf = groups[0].Entries;
        Assert.Equal(["Bloodline", "Black Country Communion"], memberOf.Select(entry => entry.Name));
        Assert.Equal(("1991", "1996", band.ToString(), "Artist"), (memberOf[0].Begin, memberOf[0].End, memberOf[0].Id, memberOf[0].TargetKind));
        Assert.Equal(["guitar", "original"], memberOf[0].Qualifiers);
        Assert.Equal("Label", groups[3].Entries[0].TargetKind);
        Assert.Empty(groups[1].Entries[0].Qualifiers);
    }

    [Fact]
    public void ALinkIsGroupedByItsTypeElseByWhereItGoesAndKeepsItsEndedFlag()
    {
        ArtistLink Of(string type, string url, bool ended = false) => ArtistLinks.Of(new MusicBrainzLink(type, url, ended));

        Assert.Equal("Official", Of("official homepage", "https://jbonamassa.com").Kind);
        Assert.Equal("Concerts", Of("other databases", "https://www.setlist.fm/setlists/x").Kind);
        Assert.Equal("Concerts", Of("songkick", "https://songkick.com/x").Kind);
        Assert.Equal("Lyrics", Of("other databases", "https://genius.com/artists/x").Kind);
        Assert.Equal("Images", Of("image", "https://commons.wikimedia.org/wiki/File:x.jpg").Kind);
        Assert.Equal("Other", Of("strange", "https://x.example").Kind);
        Assert.Equal("Other", Of("strange", "not an address").Kind);
        Assert.True(Of("social network", "https://plus.google.com/x", ended: true).Ended);
        Assert.False(Of("social network", "https://facebook.com/x").Ended);
    }

    private static string Id(int number) => new Guid(number, 0, 0, new byte[8]).ToString();

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class FakeKept : IMusicBrainz
    {
        public Dictionary<Guid, KeptArtist> Kept { get; } = [];
        public Dictionary<Guid, MusicBrainzArtist> Answers { get; } = [];
        public List<Guid> AskedAgain { get; } = [];
        public bool Unreachable { get; set; }

        public Task<KeptArtist?> FindKeptArtistAsync(Guid artistId, CancellationToken cancellationToken) =>
            Task.FromResult(Kept.GetValueOrDefault(artistId));

        public Task<MusicBrainzArtist?> AskArtistAgainAsync(Guid artistId, CancellationToken cancellationToken)
        {
            if (Unreachable)
            {
                throw new MusicBrainzUnavailableException("down");
            }

            AskedAgain.Add(artistId);
            var answer = Answers.GetValueOrDefault(artistId);
            Kept[artistId] = new KeptArtist(answer, Now);
            return Task.FromResult(answer);
        }

        public Task<MusicBrainzArtist?> FindArtistAsync(Guid artistId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<MusicBrainzRelease?> FindReleaseAsync(Guid releaseId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<MusicBrainzWork?> FindWorkAsync(Guid workId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<MusicBrainzReleaseHit>> SearchReleasesAsync(string query, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private static MusicBrainzArtist Artist(int number, string name, params MusicBrainzReleaseGroup[] groups) =>
        new(new Guid(number, 0, 0, new byte[8]), name, null, "Person", null, null, null, null, null, false, [], [], [], groups);

    /// <summary>Artists 1..count, each holding one album, named "Artist N".</summary>
    private async Task<(TestLibrary Library, LibraryReleaseCalendar Calendar, FakeKept Fake)> StartAsync(int count)
    {
        var library = await TestLibrary.CreateAsync(postgres, roots: 1);
        for (var number = 1; number <= count; number++)
        {
            library.Add(1, $"Artist {number}/Album {number}/01.flac", 200, [$"title=Song {number}", $"album=Album {number}", $"artist=Artist {number}", $"album_artist=Artist {number}", $"musicbrainz_artistid={Id(number)}"]);
        }

        await library.ScanAsync();
        var fake = new FakeKept();
        return (library, new LibraryReleaseCalendar(library.Get<ILibraryCatalogue>(), fake, new FixedClock()), fake);
    }

    private static ReleaseCalendarQuery Query(IReadOnlyCollection<string>? followed = null, IReadOnlyCollection<WantedRelease>? wanted = null) =>
        new(MusicScope.Everything, followed ?? [], wanted ?? [], From, To, Today);

    [Fact]
    public async Task AKeptArtistsReleasesAreDatedMarkedUpcomingHeldFollowingAndWantedAndOrderedByDay()
    {
        var (library, calendar, fake) = await StartAsync(1);
        await using var _ = library;
        fake.Kept[Guid.Parse(Id(1))] = new KeptArtist(Artist(1, "Artist 1",
            Group("Album 1", "Album", "2026-12-04"),
            Group("Wanted Live", "Album", "2027-02-19", "Live"),
            Group("Plain Single", "Single", "2026-12-11"),
            Group("Only a month", "Album", "2026-12"),
            Group("Long ago", "Album", "1999-01-01")), Now);

        var answer = await calendar.GetAsync(Query(followed: ["artist 1"], wanted: [new WantedRelease("Artist 1", "WANTED live")]), Cancel);

        Assert.Equal(0, answer.ArtistsNotYetAsked);
        Assert.Empty(fake.AskedAgain);
        Assert.Equal(["Album 1", "Plain Single", "Wanted Live"], answer.Releases.Select(release => release.Title));
        var held = answer.Releases[0];
        Assert.Equal((new DateOnly(2026, 12, 4), "Album", false, true, true), (held.Date, held.Kind, held.IsUpcoming, held.IsHeld, held.IsFollowing));
        Assert.NotNull(held.AlbumId);
        Assert.False(held.IsWanted);
        var single = answer.Releases[1];
        Assert.Equal((true, false, false), (single.IsUpcoming, single.IsHeld, single.IsWanted));
        var wanted = answer.Releases[2];
        Assert.Equal(("Live", true, true), (wanted.Kind, wanted.IsUpcoming, wanted.IsWanted));
        Assert.Equal("Artist 1", wanted.ArtistName);
    }

    [Fact]
    public async Task AnArtistNobodyFollowsIsOnTheCalendarMarkedNotFollowing()
    {
        var (library, calendar, fake) = await StartAsync(1);
        await using var _ = library;
        fake.Kept[Guid.Parse(Id(1))] = new KeptArtist(Artist(1, "Artist 1", Group("New", "Album", "2026-12-20")), Now);

        var release = Assert.Single((await calendar.GetAsync(Query(), Cancel)).Releases);

        Assert.False(release.IsFollowing);
    }

    [Fact]
    public async Task AReadAsksAtMostThreeNeverAskedArtistsFollowedFirstAndSaysHowManyAreLeft()
    {
        var (library, calendar, fake) = await StartAsync(5);
        await using var _ = library;
        for (var number = 1; number <= 5; number++)
        {
            fake.Answers[Guid.Parse(Id(number))] = Artist(number, $"Artist {number}", Group($"Release {number}", "Album", $"2026-12-{10 + number}"));
        }

        var answer = await calendar.GetAsync(Query(followed: ["Artist 5", "Artist 4"]), Cancel);

        Assert.Equal(LibraryReleaseCalendar.MostAskedPerRead, fake.AskedAgain.Count);
        Assert.Equal([Guid.Parse(Id(4)), Guid.Parse(Id(5))], fake.AskedAgain.Take(2).Order());
        Assert.Equal(2, answer.ArtistsNotYetAsked);
        Assert.Equal(3, answer.Releases.Count);

        var next = await calendar.GetAsync(Query(followed: ["Artist 5", "Artist 4"]), Cancel);

        Assert.Equal(0, next.ArtistsNotYetAsked);
        Assert.Equal(5, next.Releases.Count);
    }

    [Fact]
    public async Task AKeptAnswerOlderThanAWeekIsAskedAgainAndAFreshOneIsNot()
    {
        var (library, calendar, fake) = await StartAsync(2);
        await using var _ = library;
        fake.Kept[Guid.Parse(Id(1))] = new KeptArtist(Artist(1, "Artist 1"), Now - LibraryReleaseCalendar.StaleAfter - TimeSpan.FromMinutes(1));
        fake.Kept[Guid.Parse(Id(2))] = new KeptArtist(Artist(2, "Artist 2"), Now - LibraryReleaseCalendar.StaleAfter + TimeSpan.FromMinutes(1));
        fake.Answers[Guid.Parse(Id(1))] = Artist(1, "Artist 1", Group("Fresh news", "Album", "2026-12-24"));

        var answer = await calendar.GetAsync(Query(), Cancel);

        Assert.Equal([Guid.Parse(Id(1))], fake.AskedAgain);
        Assert.Equal(["Fresh news"], answer.Releases.Select(release => release.Title));
        Assert.Equal(0, answer.ArtistsNotYetAsked);
    }

    [Fact]
    public async Task MusicBrainzBeingDownAnswersWhatIsKeptAndNamesWhatIsMissing()
    {
        var (library, calendar, fake) = await StartAsync(2);
        await using var _ = library;
        fake.Kept[Guid.Parse(Id(1))] = new KeptArtist(Artist(1, "Artist 1", Group("Kept one", "Album", "2026-12-24")), Now);
        fake.Unreachable = true;

        var answer = await calendar.GetAsync(Query(), Cancel);

        Assert.Equal(["Kept one"], answer.Releases.Select(release => release.Title));
        Assert.Equal(1, answer.ArtistsNotYetAsked);
    }

    [Fact]
    public async Task AnArtistWithoutAnIdOrOutsideTheScopeIsNotAsked()
    {
        var (library, _, fake) = await StartAsync(1);
        await using var __ = library;
        library.Add(1, "Nobody/Album/01.flac", 200, ["title=X", "album=Album", "artist=Nobody", "album_artist=Nobody"]);
        await library.ScanAsync();
        var calendar = new LibraryReleaseCalendar(library.Get<ILibraryCatalogue>(), fake, new FixedClock());
        fake.Answers[Guid.Parse(Id(1))] = Artist(1, "Artist 1");

        await calendar.GetAsync(Query(followed: ["Nobody"]), Cancel);
        await calendar.GetAsync(new ReleaseCalendarQuery(new MusicScope([999]), [], [], From, To, Today), Cancel);

        Assert.Equal([Guid.Parse(Id(1))], fake.AskedAgain);
    }
}
