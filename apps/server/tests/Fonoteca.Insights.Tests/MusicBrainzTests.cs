using System.Diagnostics;
using System.Net;
using Fonoteca.Sdk.MusicBrainz;

namespace Fonoteca.Insights.Tests;

public sealed class MusicBrainzTests(Postgres postgres)
{
    private const string ArtistLookup = "https://musicbrainz.test/ws/2/artist/" + TestInsights.Artist;
    private const string Browse = "https://musicbrainz.test/ws/2/release-group?artist=" + TestInsights.Artist;
    private const string ReleaseLookup = "https://musicbrainz.test/ws/2/release/" + TestInsights.Release;
    private const string WorkId = "6f9d0b2e-4a8f-4f2e-9d57-0c5cbd3f1a11";
    private const string WorkLookup = "https://musicbrainz.test/ws/2/work/" + WorkId;

    private const string ArtistDocument = """
        {"id":"b10bbbfc-cf9e-42e0-be17-e2c3e1d2600d","name":"The Beatles","sort-name":"Beatles, The","type":"Group",
         "disambiguation":"","country":"GB","area":{"name":"United Kingdom"},
         "life-span":{"begin":"1960","end":"1970-04-10","ended":true},
         "aliases":[{"name":"Beatles","sort-name":"Beatles","locale":"en","type":"Search hint","primary":false}],
         "relations":[
           {"type":"wikidata","target-type":"url","url":{"resource":"https://www.wikidata.org/wiki/Q1299"}},
           {"type":"member of band","target-type":"artist","direction":"backward","begin":"1960","end":null,
            "artist":{"id":"ba550d0e-adac-4864-b88b-407cab5e76af","name":"Paul McCartney"}}]}
        """;

    private const string BrowseDocument = """
        {"release-group-count":2,"release-groups":[
          {"id":"1b022e01-4da6-387b-8658-8678046e4cef","title":"Abbey Road","primary-type":"Album","secondary-types":[],"first-release-date":"1969-09-26"},
          {"id":"2b022e01-4da6-387b-8658-8678046e4cef","title":"Live at the BBC","primary-type":"Album","secondary-types":["Live"],"first-release-date":"1994-11"}]}
        """;

    private static TestInsights WithTheArtist(TestInsights insights)
    {
        insights.Services.Says(ArtistLookup, ArtistDocument).Says(Browse, BrowseDocument);
        return insights;
    }

    [Fact]
    public async Task AnArtistComesWithItsFactsLinksRelationsAndReleaseGroups()
    {
        await using var insights = WithTheArtist(await TestInsights.CreateAsync(postgres));

        var artist = await insights.MusicBrainz.FindArtistAsync(Guid.Parse(TestInsights.Artist), TestContext.Current.CancellationToken);

        Assert.Equal(("The Beatles", "Beatles, The", "Group", "GB", "United Kingdom"), (artist!.Name, artist.SortName, artist.Type, artist.Country, artist.Area));
        Assert.Null(artist.Disambiguation);
        Assert.Equal(("1960", "1970-04-10", true), (artist.Begin, artist.End, artist.Ended));
        Assert.Equal("Beatles", Assert.Single(artist.Aliases).Name);
        var link = Assert.Single(artist.Links);
        Assert.Equal(("wikidata", "https://www.wikidata.org/wiki/Q1299"), (link.Type, link.Url));
        var relation = Assert.Single(artist.Relations);
        Assert.Equal(("member of band", "Paul McCartney", "backward"), (relation.Type, relation.ArtistName, relation.Direction));
        Assert.Equal(["Abbey Road", "Live at the BBC"], artist.ReleaseGroups.Select(group => group.Title));
        Assert.Equal(["Live"], artist.ReleaseGroups[1].SecondaryTypes);
        Assert.Equal("1994-11", artist.ReleaseGroups[1].FirstReleaseDate);
    }

    private const string RichArtistDocument = """
        {"id":"b10bbbfc-cf9e-42e0-be17-e2c3e1d2600d","name":"Joe Bonamassa","sort-name":"Bonamassa, Joe","type":"Person","gender":"Male",
         "life-span":{"begin":"1977-05-08","ended":false},"begin-area":{"name":"Utica"},"ipis":["00343641965"],
         "rating":{"value":4.15,"votes-count":7},
         "tags":[{"name":"usa","count":1},{"name":"english","count":3}],
         "genres":[{"name":"blues rock","count":9}],
         "relations":[
           {"type":"social network","target-type":"url","ended":true,"url":{"resource":"https://plus.google.com/x"}},
           {"type":"official homepage","target-type":"url","url":{"resource":"https://jbonamassa.com"}},
           {"type":"member of band","target-type":"artist","direction":"forward","begin":"2009","end":"2013","attributes":["electric guitar","original"],
            "artist":{"id":"ba550d0e-adac-4864-b88b-407cab5e76af","name":"Black Country Communion"}},
           {"type":"founder","target-type":"label","direction":"forward","begin":"2008","attributes":[],
            "label":{"id":"0c5cbd3f-1a11-4f2e-9d57-6f9d0b2e4a8f","name":"Journeyman Records"}}]}
        """;

    [Fact]
    public async Task AnArtistComesWithGenderIpiRatingTagsQualifiersLabelTiesAndEndedLinks()
    {
        await using var insights = await TestInsights.CreateAsync(postgres);
        insights.Services.Says(ArtistLookup, RichArtistDocument).Says(Browse, BrowseDocument);

        var artist = (await insights.MusicBrainz.FindArtistAsync(Guid.Parse(TestInsights.Artist), TestContext.Current.CancellationToken))!;

        Assert.Equal(("Male", "Utica"), (artist.Gender, artist.BeginArea));
        Assert.Equal(["00343641965"], artist.Ipis);
        Assert.Equal(new MusicBrainzRating(4.15, 7), artist.Rating);
        Assert.Equal(["english", "usa"], artist.Tags!.Select(tag => tag.Name));
        Assert.Equal(["blues rock"], artist.Genres!.Select(tag => tag.Name));
        Assert.Equal([true, false], artist.Links.Select(link => link.Ended));
        Assert.Equal(["electric guitar", "original"], Assert.Single(artist.Relations).Attributes);
        var label = Assert.Single(artist.LabelRelations!);
        Assert.Equal(("founder", "Journeyman Records", "2008"), (label.Type, label.LabelName, label.Begin));
    }

    [Fact]
    public async Task AKeptArtistIsReadWithoutAskingAndNothingKeptIsNull()
    {
        await using var insights = WithTheArtist(await TestInsights.CreateAsync(postgres));
        var id = Guid.Parse(TestInsights.Artist);

        Assert.Null(await insights.MusicBrainz.FindKeptArtistAsync(id, TestContext.Current.CancellationToken));
        Assert.Empty(insights.Services.Asked);
        await insights.MusicBrainz.FindArtistAsync(id, TestContext.Current.CancellationToken);
        insights.Clock.Elapsed = TimeSpan.FromDays(30);
        var asked = insights.Services.Asked.Count;
        var kept = await insights.MusicBrainz.FindKeptArtistAsync(id, TestContext.Current.CancellationToken);

        Assert.Equal("The Beatles", kept!.Artist!.Name);
        Assert.Equal(asked, insights.Services.Asked.Count);
        Assert.True(kept.AskedAt < insights.Clock.GetUtcNow());
    }

    [Fact]
    public async Task AskingAnArtistAgainReplacesWhatIsKeptAndAnOutageLeavesItStanding()
    {
        await using var insights = WithTheArtist(await TestInsights.CreateAsync(postgres));
        var id = Guid.Parse(TestInsights.Artist);
        await insights.MusicBrainz.FindArtistAsync(id, TestContext.Current.CancellationToken);

        insights.Services.Says(Browse, """{"release-group-count":1,"release-groups":[{"id":"3b022e01-4da6-387b-8658-8678046e4cef","title":"Let It Be","primary-type":"Album","secondary-types":[],"first-release-date":"2027-01-02"}]}""");
        var again = await insights.MusicBrainz.AskArtistAgainAsync(id, TestContext.Current.CancellationToken);
        Assert.Equal(["Let It Be"], again!.ReleaseGroups.Select(group => group.Title));

        insights.Services.Says(ArtistLookup, "busy", HttpStatusCode.ServiceUnavailable);
        var standing = await insights.MusicBrainz.AskArtistAgainAsync(id, TestContext.Current.CancellationToken);
        Assert.Equal(["Let It Be"], standing!.ReleaseGroups.Select(group => group.Title));
        var kept = await insights.MusicBrainz.FindKeptArtistAsync(id, TestContext.Current.CancellationToken);
        Assert.Equal(["Let It Be"], kept!.Artist!.ReleaseGroups.Select(group => group.Title));
    }

    [Fact]
    public async Task AskingAgainWithNothingKeptAndAnOutageThrows()
    {
        await using var insights = await TestInsights.CreateAsync(postgres);
        insights.Services.Says(ArtistLookup, "busy", HttpStatusCode.ServiceUnavailable);

        await Assert.ThrowsAsync<MusicBrainzUnavailableException>(() =>
            insights.MusicBrainz.AskArtistAgainAsync(Guid.Parse(TestInsights.Artist), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ReleaseGroupsArePagedToTheEnd()
    {
        await using var insights = await TestInsights.CreateAsync(postgres);
        var first = string.Join(',', Enumerable.Range(0, 100).Select(number => Group(number)));
        insights.Services.Says(ArtistLookup, ArtistDocument)
            .Says($"{Browse}&limit=100&offset=0", $$"""{"release-group-count":101,"release-groups":[{{first}}]}""")
            .Says($"{Browse}&limit=100&offset=100", $$"""{"release-group-count":101,"release-groups":[{{Group(100)}}]}""");

        var artist = await insights.MusicBrainz.FindArtistAsync(Guid.Parse(TestInsights.Artist), TestContext.Current.CancellationToken);

        Assert.Equal(101, artist!.ReleaseGroups.Count);
        static string Group(int number) =>
            $$"""{"id":"{{new Guid(number, 0, 0, new byte[8])}}","title":"Album {{number}}","primary-type":"Album","secondary-types":[]}""";
    }

    [Fact]
    public async Task AnAnswerIsAskedOnceAndKeptForGood()
    {
        await using var insights = WithTheArtist(await TestInsights.CreateAsync(postgres));

        await insights.MusicBrainz.FindArtistAsync(Guid.Parse(TestInsights.Artist), TestContext.Current.CancellationToken);
        var asked = insights.Services.Asked.Count;
        insights.Clock.Elapsed = TimeSpan.FromDays(365);
        var again = await insights.MusicBrainz.FindArtistAsync(Guid.Parse(TestInsights.Artist), TestContext.Current.CancellationToken);

        Assert.Equal("The Beatles", again!.Name);
        Assert.Equal(asked, insights.Services.Asked.Count);
    }

    [Fact]
    public async Task NothingFoundIsStampedAndAskedAgainOnlyAfterAWeek()
    {
        await using var insights = await TestInsights.CreateAsync(postgres);
        insights.Services.Says(ArtistLookup, "", HttpStatusCode.NotFound);
        var id = Guid.Parse(TestInsights.Artist);

        Assert.Null(await insights.MusicBrainz.FindArtistAsync(id, TestContext.Current.CancellationToken));
        insights.Clock.Elapsed = TimeSpan.FromDays(6);
        Assert.Null(await insights.MusicBrainz.FindArtistAsync(id, TestContext.Current.CancellationToken));
        Assert.Single(insights.Services.Asked);

        insights.Clock.Elapsed = TimeSpan.FromDays(8);
        insights.Services.Says(ArtistLookup, ArtistDocument).Says(Browse, BrowseDocument);
        var found = await insights.MusicBrainz.FindArtistAsync(id, TestContext.Current.CancellationToken);

        Assert.Equal("The Beatles", found!.Name);
    }

    [Fact]
    public async Task AFailureIsNeverStoredSoTheNextCallAsksAgain()
    {
        await using var insights = await TestInsights.CreateAsync(postgres);
        insights.Services.Says(ArtistLookup, "busy", HttpStatusCode.ServiceUnavailable);
        var id = Guid.Parse(TestInsights.Artist);

        await Assert.ThrowsAsync<MusicBrainzUnavailableException>(() => insights.MusicBrainz.FindArtistAsync(id, TestContext.Current.CancellationToken));
        WithTheArtist(insights);
        var artist = await insights.MusicBrainz.FindArtistAsync(id, TestContext.Current.CancellationToken);

        Assert.Equal("The Beatles", artist!.Name);
    }

    [Fact]
    public async Task AFailureWhileBrowsingStoresNoHalfAnArtist()
    {
        await using var insights = await TestInsights.CreateAsync(postgres);
        insights.Services.Says(ArtistLookup, ArtistDocument).Says(Browse, "busy", HttpStatusCode.TooManyRequests);
        var id = Guid.Parse(TestInsights.Artist);

        await Assert.ThrowsAsync<MusicBrainzUnavailableException>(() => insights.MusicBrainz.FindArtistAsync(id, TestContext.Current.CancellationToken));
        insights.Services.Says(Browse, BrowseDocument);
        var artist = await insights.MusicBrainz.FindArtistAsync(id, TestContext.Current.CancellationToken);

        Assert.Equal(2, artist!.ReleaseGroups.Count);
    }

    [Fact]
    public async Task TwoCallersForOneIdAskOnce()
    {
        await using var insights = WithTheArtist(await TestInsights.CreateAsync(postgres));
        var id = Guid.Parse(TestInsights.Artist);

        await Task.WhenAll(
            insights.MusicBrainz.FindArtistAsync(id, TestContext.Current.CancellationToken),
            insights.MusicBrainz.FindArtistAsync(id, TestContext.Current.CancellationToken));

        Assert.Equal(2, insights.Services.Asked.Count);
    }

    [Fact]
    public async Task ARequestWaitsForTheGapBetweenCalls()
    {
        await using var insights = WithTheArtist(await TestInsights.CreateAsync(postgres, options => options.RequestGap = TimeSpan.FromMilliseconds(300)));

        var clock = Stopwatch.StartNew();
        await insights.MusicBrainz.FindArtistAsync(Guid.Parse(TestInsights.Artist), TestContext.Current.CancellationToken);

        Assert.True(clock.Elapsed >= TimeSpan.FromMilliseconds(250), clock.Elapsed.ToString());
        Assert.All(insights.Services.Agents, agent => Assert.Equal("Fonoteca/1", agent));
    }

    [Fact]
    public async Task AReleaseComesWithItsTrackListAndLengths()
    {
        await using var insights = await TestInsights.CreateAsync(postgres);
        insights.Services.Says(ReleaseLookup, """
            {"id":"f5bd57e4-9fb0-42a4-bc4d-d0ab1c6e9d0f","title":"Abbey Road","status":"Official","date":"1969-09","country":"GB","barcode":"",
             "artist-credit":[{"name":"Simon","joinphrase":" & "},{"name":"Garfunkel","joinphrase":""}],
             "release-group":{"id":"1b022e01-4da6-387b-8658-8678046e4cef","primary-type":"Album"},
             "media":[{"position":1,"format":"CD","title":"","tracks":[
               {"position":1,"number":"1","title":"Come Together","length":259000,"recording":{"id":"3b022e01-4da6-387b-8658-8678046e4cef"}},
               {"position":2,"number":"2","title":"Something","length":null}]}]}
            """);

        var release = await insights.MusicBrainz.FindReleaseAsync(Guid.Parse(TestInsights.Release), TestContext.Current.CancellationToken);

        Assert.Equal(("Abbey Road", "Simon & Garfunkel", "1969-09", "Album"), (release!.Title, release.ArtistCredit, release.Date, release.ReleaseGroupType));
        Assert.Equal(Guid.Parse(TestInsights.Group), release.ReleaseGroupId);
        Assert.Null(release.Barcode);
        var medium = Assert.Single(release.Media);
        Assert.Equal("CD", medium.Format);
        Assert.Equal([259000, null], medium.Tracks.Select(track => track.LengthMilliseconds));
        Assert.Equal(["Come Together", "Something"], medium.Tracks.Select(track => track.Title));
        Assert.NotNull(medium.Tracks[0].RecordingId);
        Assert.Contains("inc=recordings", insights.Services.Asked[0].Query);
    }

    [Fact]
    public async Task AWorkComesWithItsWritersAndRecordings()
    {
        await using var insights = await TestInsights.CreateAsync(postgres);
        insights.Services.Says(WorkLookup, """
            {"id":"6f9d0b2e-4a8f-4f2e-9d57-0c5cbd3f1a11","title":"Symphony No. 5","type":"Symphony","languages":["zxx"],
             "relations":[
               {"type":"composer","target-type":"artist","direction":"backward","artist":{"id":"1f9df192-a621-4f54-8850-2c5373b7eac9","name":"Ludwig van Beethoven"}},
               {"type":"performance","target-type":"recording","direction":"backward","recording":{"id":"3b022e01-4da6-387b-8658-8678046e4cef","title":"Symphony No. 5: I","length":420000}}]}
            """);

        var work = await insights.MusicBrainz.FindWorkAsync(Guid.Parse(WorkId), TestContext.Current.CancellationToken);

        Assert.Equal(("Symphony No. 5", "Symphony"), (work!.Title, work.Type));
        Assert.Equal("Ludwig van Beethoven", Assert.Single(work.Writers).ArtistName);
        var recording = Assert.Single(work.Recordings);
        Assert.Equal(("Symphony No. 5: I", 420000), (recording.Title, recording.LengthMilliseconds));
    }

    [Fact]
    public async Task AReleaseSearchReturnsHitsAndKeepsNothing()
    {
        await using var insights = await TestInsights.CreateAsync(postgres);
        insights.Services.Says("https://musicbrainz.test/ws/2/release?query=", """
            {"releases":[{"id":"f5bd57e4-9fb0-42a4-bc4d-d0ab1c6e9d0f","score":100,"title":"Abbey Road","date":"1969","country":"GB","track-count":17,
              "artist-credit":[{"name":"The Beatles"}],"release-group":{"id":"1b022e01-4da6-387b-8658-8678046e4cef"}}]}
            """);

        var hits = await insights.MusicBrainz.SearchReleasesAsync("release:\"Abbey Road\" & x", TestContext.Current.CancellationToken);
        await insights.MusicBrainz.SearchReleasesAsync("release:\"Abbey Road\" & x", TestContext.Current.CancellationToken);

        var hit = Assert.Single(hits);
        Assert.Equal(("Abbey Road", "The Beatles", 17, 100), (hit.Title, hit.ArtistCredit, hit.TrackCount, hit.Score));
        Assert.Equal(2, insights.Services.Asked.Count);
        Assert.Contains("%26%20x", insights.Services.Asked[0].Query);
    }

    [Fact]
    public async Task ABlankSearchAsksNothing()
    {
        await using var insights = await TestInsights.CreateAsync(postgres);

        Assert.Empty(await insights.MusicBrainz.SearchReleasesAsync("  ", TestContext.Current.CancellationToken));
        Assert.Empty(insights.Services.Asked);
    }
}
