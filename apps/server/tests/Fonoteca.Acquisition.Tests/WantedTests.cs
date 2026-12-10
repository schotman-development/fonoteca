using Fonoteca.Acquisition.Wanted;

namespace Fonoteca.Acquisition.Tests;

public sealed class WantedTests(Postgres postgres)
{
    private static async Task<Harness> FollowingTheBeatlesAsync(Postgres postgres)
    {
        var harness = await Harness.CreateAsync(postgres);
        await harness.Follows.AddAsync("ann", "the beatles", TestContext.Current.CancellationToken);
        return harness;
    }

    [Fact]
    public async Task AnAlbumAProviderOffersAndTheLibraryLacksIsWanted()
    {
        await using var harness = await FollowingTheBeatlesAsync(postgres);
        var cancellation = TestContext.Current.CancellationToken;

        await harness.Wanted.RefreshAsync("ann", cancellation);
        var wanted = await harness.Wanted.GetAsync("ann", cancellation);

        var album = Assert.Single(wanted.Albums);
        Assert.Equal(("the beatles", "Abbey Road", 1969), (album.Artist, album.Title, album.Year));
        Assert.Equal(("qobuz", "al-1"), (album.Offers.Single().ProviderId, album.Offers.Single().AlbumId));
        Assert.NotNull(wanted.Answered);
    }

    [Fact]
    public async Task WhatNoProviderHasBeenAskedYetIsNotWanted()
    {
        await using var harness = await FollowingTheBeatlesAsync(postgres);

        var wanted = await harness.Wanted.GetAsync("ann", TestContext.Current.CancellationToken);

        Assert.Empty(wanted.Albums);
        Assert.Null(wanted.Answered);
    }

    [Fact]
    public async Task AnAlbumTheLibraryHoldsIsNotWanted()
    {
        await using var harness = await FollowingTheBeatlesAsync(postgres);
        var cancellation = TestContext.Current.CancellationToken;
        harness.Held.Answer.Add("The Beatles: Abbey Road (17 songs)");

        await harness.Wanted.RefreshAsync("ann", cancellation);

        Assert.Empty((await harness.Wanted.GetAsync("ann", cancellation)).Albums);
    }

    [Fact]
    public async Task AnAlbumOfAnotherArtistTheSearchAlsoFoundIsNotWanted()
    {
        await using var harness = await FollowingTheBeatlesAsync(postgres);
        var cancellation = TestContext.Current.CancellationToken;
        harness.Provider.Albums["al-2"] = Albums1.Abbey with { Id = "al-2", Title = "Tribute", Artist = "Beatles Cover Band", Artists = ["Beatles Cover Band"] };

        await harness.Wanted.RefreshAsync("ann", cancellation);

        Assert.Equal(["Abbey Road"], (await harness.Wanted.GetAsync("ann", cancellation)).Albums.Select(album => album.Title));
    }

    [Fact]
    public async Task ADismissedAlbumLeavesTheListAndComesBackWhenRestored()
    {
        await using var harness = await FollowingTheBeatlesAsync(postgres);
        var cancellation = TestContext.Current.CancellationToken;
        await harness.Wanted.RefreshAsync("ann", cancellation);

        Assert.True(await harness.Wanted.DismissAsync("ann", "The Beatles", "ABBEY ROAD", cancellation));
        var dismissed = await harness.Wanted.GetAsync("ann", cancellation);
        Assert.Empty(dismissed.Albums);
        Assert.Equal("ABBEY ROAD", Assert.Single(dismissed.Dismissed).Title);

        Assert.False(await harness.Wanted.RestoreAsync("bob", "The Beatles", "Abbey Road", cancellation));
        Assert.True(await harness.Wanted.RestoreAsync("ann", "The Beatles", "Abbey Road", cancellation));
        Assert.Single((await harness.Wanted.GetAsync("ann", cancellation)).Albums);
    }

    [Fact]
    public async Task ADismissalIsOneAccountsOwn()
    {
        await using var harness = await FollowingTheBeatlesAsync(postgres);
        var cancellation = TestContext.Current.CancellationToken;
        await harness.Follows.AddAsync("bob", "The Beatles", cancellation);
        await harness.Wanted.RefreshAsync("ann", cancellation);
        await harness.Wanted.DismissAsync("ann", "The Beatles", "Abbey Road", cancellation);

        Assert.Empty((await harness.Wanted.GetAsync("ann", cancellation)).Albums);
        Assert.Single((await harness.Wanted.GetAsync("bob", cancellation)).Albums);
    }

    [Fact]
    public async Task ADismissalNeedsUsableNames()
    {
        await using var harness = await FollowingTheBeatlesAsync(postgres);

        Assert.False(await harness.Wanted.DismissAsync("ann", "", "Abbey Road", TestContext.Current.CancellationToken));
        Assert.False(await harness.Wanted.DismissAsync("ann", "The Beatles", "Bad\0Title", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task AnAnswerIsKeptForADayAndTheNextRefreshAsksAgain()
    {
        await using var harness = await FollowingTheBeatlesAsync(postgres);
        var cancellation = TestContext.Current.CancellationToken;

        await harness.Wanted.RefreshAsync("ann", cancellation);
        harness.Time.Advance(Wanted.Wanted.AnswersKeptFor - TimeSpan.FromMinutes(1));
        await harness.Wanted.RefreshAsync("ann", cancellation);
        Assert.Equal(1, harness.Provider.Searches);

        harness.Time.Advance(TimeSpan.FromMinutes(2));
        await harness.Wanted.RefreshAsync("ann", cancellation);
        Assert.Equal(2, harness.Provider.Searches);
    }

    [Fact]
    public async Task AnAnswerIsSharedByEveryAccountFollowingTheArtist()
    {
        await using var harness = await FollowingTheBeatlesAsync(postgres);
        var cancellation = TestContext.Current.CancellationToken;
        await harness.Follows.AddAsync("bob", "The Beatles", cancellation);

        await harness.Wanted.RefreshAsync("ann", cancellation);
        await harness.Wanted.RefreshAsync("bob", cancellation);

        Assert.Equal(1, harness.Provider.Searches);
        Assert.Single((await harness.Wanted.GetAsync("bob", cancellation)).Albums);
    }

    [Fact]
    public async Task AProviderThatIsDownKeepsItsEarlierAnswerAndIsSaidAndIsAskedAgainAtOnce()
    {
        await using var harness = await FollowingTheBeatlesAsync(postgres);
        var cancellation = TestContext.Current.CancellationToken;
        await harness.Wanted.RefreshAsync("ann", cancellation);
        harness.Time.Advance(Wanted.Wanted.AnswersKeptFor + TimeSpan.FromHours(1));
        harness.Provider.SearchFails = true;

        await harness.Wanted.RefreshAsync("ann", cancellation);
        var failed = await harness.Wanted.GetAsync("ann", cancellation);

        Assert.Single(failed.Albums);
        var problem = Assert.Single(failed.Problems);
        Assert.Equal(("the beatles", "qobuz"), (problem.Artist, problem.ProviderId));

        harness.Provider.SearchFails = false;
        await harness.Wanted.RefreshAsync("ann", cancellation);
        Assert.Empty((await harness.Wanted.GetAsync("ann", cancellation)).Problems);
    }

    [Fact]
    public async Task AProviderThatWasDownFromTheStartLeavesNothingWantedAndIsSaid()
    {
        await using var harness = await FollowingTheBeatlesAsync(postgres);
        var cancellation = TestContext.Current.CancellationToken;
        harness.Provider.SearchFails = true;

        await harness.Wanted.RefreshAsync("ann", cancellation);
        var wanted = await harness.Wanted.GetAsync("ann", cancellation);

        Assert.Empty(wanted.Albums);
        Assert.Single(wanted.Problems);
        Assert.Null(wanted.Answered);
    }
}
