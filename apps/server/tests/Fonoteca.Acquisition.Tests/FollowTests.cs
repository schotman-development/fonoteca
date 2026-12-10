using Fonoteca.Acquisition.Follow;

namespace Fonoteca.Acquisition.Tests;

public sealed class FollowTests(Postgres postgres)
{
    [Fact]
    public async Task AnArtistIsFollowedOnceHoweverItIsSpelledAndEachAccountFollowsItsOwn()
    {
        await using var harness = await Harness.CreateAsync(postgres);
        var cancellation = TestContext.Current.CancellationToken;

        Assert.Equal(FollowOutcome.Added, await harness.Follows.AddAsync("ann", "  Björk ", cancellation));
        Assert.Equal(FollowOutcome.AlreadyFollowed, await harness.Follows.AddAsync("ann", "BJORK", cancellation));
        Assert.Equal(FollowOutcome.Added, await harness.Follows.AddAsync("bob", "Björk", cancellation));

        Assert.Equal(["Björk"], (await harness.Follows.GetAsync("ann", cancellation)).Select(follow => follow.Name));
        Assert.True(await harness.Follows.RemoveAsync("ann", "bjork", cancellation));
        Assert.False(await harness.Follows.RemoveAsync("ann", "bjork", cancellation));
        Assert.Single(await harness.Follows.GetAsync("bob", cancellation));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Bad\0Name")]
    [InlineData("Tab\tName")]
    public async Task AnUnusableNameIsRefused(string name)
    {
        await using var harness = await Harness.CreateAsync(postgres);

        Assert.Equal(FollowOutcome.BadName, await harness.Follows.AddAsync("ann", name, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ATooLongNameIsRefusedAndTheListIsBounded()
    {
        await using var harness = await Harness.CreateAsync(postgres);
        var cancellation = TestContext.Current.CancellationToken;

        Assert.Equal(FollowOutcome.BadName, await harness.Follows.AddAsync("ann", new string('a', Names.MaximumLength + 1), cancellation));
        Assert.Equal(FollowOutcome.Added, await harness.Follows.AddAsync("ann", new string('a', Names.MaximumLength), cancellation));
        for (var count = 1; count < FollowStore.MaximumPerAccount; count++)
        {
            Assert.Equal(FollowOutcome.Added, await harness.Follows.AddAsync("ann", $"Artist {count}", cancellation));
        }

        Assert.Equal(FollowOutcome.TooMany, await harness.Follows.AddAsync("ann", "One more", cancellation));
    }
}
