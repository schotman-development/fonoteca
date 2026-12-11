using Fonoteca.Acquisition.Upgrade;
using Fonoteca.Acquisition.Wanted;
using Fonoteca.Sdk.Downloads;

namespace Fonoteca.Acquisition.Tests;

public sealed class WantsAndUpgradesTests(Postgres postgres)
{
    private static readonly NewWant AbbeyRoad = new("The Beatles", "Abbey Road", 1969, "9f4d3c2e-1b6a-4c75-8f01-0a1b2c3d4e5f");

    private static HeldAlbum HeldMp3(string id = "a1", string title = "Abbey Road") =>
        new(id, "The Beatles", title, 1969, "MP3 320", HeldTier.Lossy, 2);

    [Fact]
    public async Task AWantedAlbumIsListedWithWhatProvidersOfferOfItWithoutFollowingTheArtist()
    {
        await using var harness = await Harness.CreateAsync(postgres);
        var cancellation = TestContext.Current.CancellationToken;

        Assert.Equal(WantOutcome.Added, await harness.Wanted.WantAsync("ann", AbbeyRoad, cancellation));
        await harness.Wanted.RefreshAsync("ann", cancellation);
        var album = Assert.Single((await harness.Wanted.GetAsync("ann", cancellation)).Albums);

        Assert.Equal((WantedReason.Requested, "Abbey Road", 1969, AbbeyRoad.ReleaseGroupId), (album.Reason, album.Title, album.Year, album.ReleaseGroupId));
        var offer = Assert.Single(album.Offers);
        Assert.Equal(("al-1", "FLAC 16/44.1", true), (offer.AlbumId, offer.Format, offer.CanDownload));
    }

    [Fact]
    public async Task AWantNoProviderOffersIsStillListedAsWantedWithNoOffer()
    {
        await using var harness = await Harness.CreateAsync(postgres);
        var cancellation = TestContext.Current.CancellationToken;
        await harness.Wanted.WantAsync("ann", new NewWant("The Beatles", "Let It Be", null, null), cancellation);
        await harness.Wanted.RefreshAsync("ann", cancellation);

        var album = Assert.Single((await harness.Wanted.GetAsync("ann", cancellation)).Albums);

        Assert.Equal("Let It Be", album.Title);
        Assert.Empty(album.Offers);
    }

    [Fact]
    public async Task AWantedAlbumTheLibraryHoldsLeavesTheList()
    {
        await using var harness = await Harness.CreateAsync(postgres);
        var cancellation = TestContext.Current.CancellationToken;
        await harness.Wanted.WantAsync("ann", AbbeyRoad, cancellation);
        harness.Held.Answer.Add("The Beatles: Abbey Road (17 songs)");

        Assert.Empty((await harness.Wanted.GetAsync("ann", cancellation)).Albums);
    }

    [Fact]
    public async Task AWantIsOneAccountsOwnAndCanBeTakenBackAndIsNotAddedTwice()
    {
        await using var harness = await Harness.CreateAsync(postgres);
        var cancellation = TestContext.Current.CancellationToken;

        Assert.Equal(WantOutcome.Added, await harness.Wanted.WantAsync("ann", AbbeyRoad, cancellation));
        Assert.Equal(WantOutcome.AlreadyWanted, await harness.Wanted.WantAsync("ann", AbbeyRoad with { Title = "ABBEY ROAD" }, cancellation));
        Assert.Empty((await harness.Wanted.GetAsync("bob", cancellation)).Albums);
        Assert.False(await harness.Wanted.UnwantAsync("bob", "The Beatles", "Abbey Road", cancellation));
        Assert.True(await harness.Wanted.UnwantAsync("ann", "the beatles", "abbey road", cancellation));
        Assert.Empty((await harness.Wanted.GetAsync("ann", cancellation)).Albums);
    }

    [Theory]
    [InlineData("", "Abbey Road", null, null)]
    [InlineData("The Beatles", "Bad\0Title", null, null)]
    [InlineData("The Beatles", "Abbey Road", 99, null)]
    [InlineData("The Beatles", "Abbey Road", null, "not-a-guid")]
    public async Task AWantNeedsUsableFacts(string artist, string title, int? year, string? releaseGroupId)
    {
        await using var harness = await Harness.CreateAsync(postgres);

        Assert.Equal(WantOutcome.Invalid, await harness.Wanted.WantAsync("ann", new NewWant(artist, title, year, releaseGroupId), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task AnAccountMayWantOnlySoMany()
    {
        await using var harness = await Harness.CreateAsync(postgres);
        var cancellation = TestContext.Current.CancellationToken;
        for (var number = 0; number < Wants.MaximumPerAccount; number++)
        {
            Assert.Equal(WantOutcome.Added, await harness.Wanted.WantAsync("ann", new NewWant("Artist", $"Album {number}", null, null), cancellation));
        }

        Assert.Equal(WantOutcome.TooMany, await harness.Wanted.WantAsync("ann", AbbeyRoad, cancellation));
        Assert.Equal(WantOutcome.Added, await harness.Wanted.WantAsync("bob", AbbeyRoad, cancellation));
    }

    [Fact]
    public async Task AFollowedArtistsAlbumThatIsAlsoWantedIsListedOnceAsRequested()
    {
        await using var harness = await Harness.CreateAsync(postgres);
        var cancellation = TestContext.Current.CancellationToken;
        await harness.Follows.AddAsync("ann", "The Beatles", cancellation);
        await harness.Wanted.WantAsync("ann", AbbeyRoad, cancellation);
        await harness.Wanted.RefreshAsync("ann", cancellation);

        Assert.Equal(WantedReason.Requested, Assert.Single((await harness.Wanted.GetAsync("ann", cancellation)).Albums).Reason);
    }

    [Fact]
    public async Task ADismissedWantLeavesTheListAndComesBack()
    {
        await using var harness = await Harness.CreateAsync(postgres);
        var cancellation = TestContext.Current.CancellationToken;
        await harness.Wanted.WantAsync("ann", AbbeyRoad, cancellation);
        await harness.Wanted.DismissAsync("ann", "The Beatles", "Abbey Road", cancellation);

        Assert.Empty((await harness.Wanted.GetAsync("ann", cancellation)).Albums);
        await harness.Wanted.RestoreAsync("ann", "The Beatles", "Abbey Road", cancellation);
        Assert.Single((await harness.Wanted.GetAsync("ann", cancellation)).Albums);
    }

    [Fact]
    public async Task AHeldAlbumBelowWhatAProviderSellsIsAnUpgradeWithBothFormats()
    {
        await using var harness = await Harness.CreateAsync(postgres);
        var cancellation = TestContext.Current.CancellationToken;
        harness.Quality.Albums["a1"] = HeldMp3();

        await harness.Wanted.RefreshAsync("ann", cancellation);
        var album = Assert.Single((await harness.Wanted.GetAsync("ann", cancellation)).Albums);

        Assert.Equal(WantedReason.Upgrade, album.Reason);
        Assert.Equal(new WantedUpgrade("a1", "MP3 320", "FLAC 16/44.1"), album.Upgrade);
        Assert.Equal(("qobuz", true), (album.Offers.Single().ProviderId, album.Offers.Single().CanDownload));
    }

    [Fact]
    public async Task AProviderThatCannotDownloadSaysSoOnItsOffers()
    {
        await using var harness = await Harness.CreateAsync(postgres);
        var cancellation = TestContext.Current.CancellationToken;
        harness.Quality.Albums["a1"] = HeldMp3();
        harness.Provider.Problem = "Needs the app secret";

        await harness.Wanted.RefreshAsync("ann", cancellation);

        Assert.False(Assert.Single((await harness.Wanted.GetAsync("ann", cancellation)).Albums).Offers.Single().CanDownload);
    }

    [Fact]
    public async Task AHeldAlbumAsGoodAsTheOfferOrWithMoreTracksIsNoUpgrade()
    {
        await using var harness = await Harness.CreateAsync(postgres);
        var cancellation = TestContext.Current.CancellationToken;
        harness.Quality.Albums["cd"] = HeldMp3("cd") with { Tier = HeldTier.CdQuality };
        harness.Quality.Albums["long"] = HeldMp3("long", "Abbey Road") with { SongCount = 3 };

        await harness.Wanted.RefreshAsync("ann", cancellation);

        Assert.Empty((await harness.Wanted.GetAsync("ann", cancellation)).Albums);
    }

    [Fact]
    public async Task AnUpgradeStopsBeingOneOnceTheLibraryHoldsTheBetterCopy()
    {
        await using var harness = await Harness.CreateAsync(postgres);
        var cancellation = TestContext.Current.CancellationToken;
        harness.Quality.Albums["a1"] = HeldMp3();
        await harness.Wanted.RefreshAsync("ann", cancellation);
        Assert.Single((await harness.Wanted.GetAsync("ann", cancellation)).Albums);

        harness.Quality.Albums["a1"] = HeldMp3() with { Tier = HeldTier.CdQuality, Format = "FLAC 16/44.1" };

        Assert.Empty((await harness.Wanted.GetAsync("ann", cancellation)).Albums);
    }

    [Fact]
    public async Task ADismissedUpgradeIsHiddenForThatAccountOnly()
    {
        await using var harness = await Harness.CreateAsync(postgres);
        var cancellation = TestContext.Current.CancellationToken;
        harness.Quality.Albums["a1"] = HeldMp3();
        await harness.Wanted.RefreshAsync("ann", cancellation);
        await harness.Wanted.DismissAsync("ann", "The Beatles", "Abbey Road", cancellation);

        Assert.Empty((await harness.Wanted.GetAsync("ann", cancellation)).Albums);
        Assert.Single((await harness.Wanted.GetAsync("bob", cancellation)).Albums);
    }

    [Fact]
    public async Task OneRefreshAsksAboutAFewHeldAlbumsAndTheNextTheRest()
    {
        await using var harness = await Harness.CreateAsync(postgres);
        var cancellation = TestContext.Current.CancellationToken;
        for (var number = 0; number < Upgrades.AlbumsPerRefresh + 5; number++)
        {
            harness.Quality.Albums[$"a{number:00}"] = HeldMp3($"a{number:00}", $"Album {number}");
        }

        await harness.Wanted.RefreshAsync("ann", cancellation);
        Assert.Equal(Upgrades.AlbumsPerRefresh, harness.Provider.Searches);

        await harness.Wanted.RefreshAsync("ann", cancellation);
        Assert.Equal(Upgrades.AlbumsPerRefresh + 5, harness.Provider.Searches);
    }

    [Fact]
    public async Task AnAnswerOfNothingIsKeptForAWeekThenAskedAgain()
    {
        await using var harness = await Harness.CreateAsync(postgres);
        var cancellation = TestContext.Current.CancellationToken;
        harness.Quality.Albums["a1"] = HeldMp3("a1", "Album The Shop Lacks");

        await harness.Wanted.RefreshAsync("ann", cancellation);
        harness.Time.Advance(Upgrades.AnswersKeptFor - TimeSpan.FromMinutes(1));
        await harness.Wanted.RefreshAsync("ann", cancellation);
        Assert.Equal(1, harness.Provider.Searches);

        harness.Time.Advance(TimeSpan.FromMinutes(2));
        await harness.Wanted.RefreshAsync("ann", cancellation);
        Assert.Equal(2, harness.Provider.Searches);
    }

    [Fact]
    public async Task AProviderThatIsDownIsNotTakenForNothingFoundAndIsAskedAgainAtOnce()
    {
        await using var harness = await Harness.CreateAsync(postgres);
        var cancellation = TestContext.Current.CancellationToken;
        harness.Quality.Albums["a1"] = HeldMp3();
        harness.Provider.SearchFails = true;
        await harness.Wanted.RefreshAsync("ann", cancellation);

        harness.Provider.SearchFails = false;
        await harness.Wanted.RefreshAsync("ann", cancellation);

        Assert.Single((await harness.Wanted.GetAsync("ann", cancellation)).Albums);
    }

    [Fact]
    public async Task TheOpenedOfferMarksWhichOfItsTracksTheHeldAlbumHas()
    {
        await using var harness = await Harness.CreateAsync(postgres);
        harness.Quality.Songs["a1"] = [new HeldSong("Come Together", 1, 1, 1, "x/01.mp3")];

        var detail = (await harness.Wanted.FindOfferAsync("qobuz", "al-1", "a1", TestContext.Current.CancellationToken))!;

        Assert.Equal([true, false], detail.Tracks.Select(track => track.Held));
        Assert.Equal(("FLAC 16/44.1", true), (detail.Format, detail.CanDownload));
        Assert.Null(await harness.Wanted.FindOfferAsync("qobuz", "nope", null, TestContext.Current.CancellationToken));
        Assert.Null(await harness.Wanted.FindOfferAsync("other", "al-1", null, TestContext.Current.CancellationToken));
    }
}
