using Fonoteca.Domain.Abstractions;
using Fonoteca.Domain.Catalogue;

namespace Fonoteca.Domain.Tests;

public sealed class ArtistMembershipsTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 30, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void EntriesComeBackOldestFirstThenByNameWithTheUndatedLast()
    {
        var json = ArtistMemberships.Write(
        [
            new(new Mbid(Guid.NewGuid()), "Zed", true, 1970, null, []),
            new(new Mbid(Guid.NewGuid()), "Undated", true, null, null, []),
            new(new Mbid(Guid.NewGuid()), "Bob", true, 1970, 1975, ["bass"]),
            new(new Mbid(Guid.NewGuid()), "Ann", true, 1966, 1968, []),
        ]);

        Assert.Equal(["Ann", "Bob", "Zed", "Undated"], ArtistMemberships.Read(json).Select(entry => entry.Name));
    }

    [Fact]
    public void AMembershipSurvivesTheRoundTrip()
    {
        var other = new Mbid(Guid.NewGuid());

        var entry = Assert.Single(ArtistMemberships.Read(ArtistMemberships.Write([new(other, "Cream", false, 1966, 1968, ["guitar", "vocals"])])));

        Assert.Equal((other.Value, "Cream", false, 1966, 1968), (entry.Other, entry.Name, entry.OtherIsGroup, entry.BeganYear, entry.EndedYear));
        Assert.Equal(["guitar", "vocals"], entry.Roles);
    }

    [Theory]
    [InlineData(null, false, false)]
    [InlineData(-1, true, true)]
    [InlineData(-400, true, true)]
    [InlineData(-6, false, true)]
    [InlineData(-8, false, false)]
    public void AnAnswerIsBelievedForGoodAndNothingForAWeek(int? daysAgo, bool foundAny, bool expected) =>
        Assert.Equal(
            expected,
            ArtistMemberships.IsFresh(daysAgo is { } days ? Now.AddDays(days) : null, foundAny, Now));

    [Theory]
    [InlineData("Person", "person")]
    [InlineData("group", "group")]
    [InlineData("Orchestra", "other")]
    [InlineData(null, "other")]
    public void TheTypeIsPersonGroupOrOther(string? type, string expected) =>
        Assert.Equal(expected, ArtistMemberships.TypeOf(type));
}
