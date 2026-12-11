using Fonoteca.Kernel.NeedsYou;

namespace Fonoteca.Kernel.Tests;

public sealed class NeedsYouCountsTests
{
    [Fact]
    public void EveryKindIsListedInOrderAndAKindNobodyReportsIsZero()
    {
        var counts = NeedsYouCounts.Sum([new(NeedKind.Unidentified, 14)]);

        Assert.Equal(Enum.GetValues<NeedKind>(), counts.Kinds.Select(kind => kind.Kind));
        Assert.Equal(14, counts.Kinds[0].Count);
        Assert.All(counts.Kinds.Skip(1), kind => Assert.Equal(0, kind.Count));
        Assert.Equal(14, counts.Total);
    }

    [Fact]
    public void SeveralSourcesReportingOneKindAreAddedUp()
    {
        var counts = NeedsYouCounts.Sum([new(NeedKind.Duplicates, 3), new(NeedKind.Damaged, 1), new(NeedKind.Duplicates, 1)]);

        Assert.Equal(4, counts.Kinds.Single(kind => kind.Kind == NeedKind.Duplicates).Count);
        Assert.Equal(5, counts.Total);
    }

    [Fact]
    public void ANegativeCountIsNotTakenOffAnother()
    {
        var counts = NeedsYouCounts.Sum([new(NeedKind.Incomplete, 3), new(NeedKind.Incomplete, -2)]);

        Assert.Equal(3, counts.Total);
    }
}
