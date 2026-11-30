using Fonoteca.Domain.Acquisition;

namespace Fonoteca.Domain.Tests;

public sealed class AlbumMatchTests
{
    private static readonly AlbumKey Rumours = new("Rumours", "Fleetwood Mac", "1977-02-04", "0603497941032");
    private static readonly AlbumKey Other = new("Tusk", "Fleetwood Mac", "1979-10-12", "0075992731723");

    private sealed record Row(AlbumKey Key);

    private static AlbumKey KeyOf(Row row) => row.Key;

    private static Row[] Rows(params AlbumKey[] keys) => [.. keys.Select(key => new Row(key))];

    [Fact]
    public void ABarcodeAnywhereInTheListBeatsAnEarlierTitle()
    {
        var decoy = Rumours with { Barcode = "1" };
        var found = AlbumMatch.Find(Rows(decoy, Rumours with { Title = "Other", Artist = "Someone" }), KeyOf, "Rumours", "Fleetwood Mac", [], 1977, "0603497941032", [], out var how);

        Assert.Equal("barcode", how);
        Assert.Equal("Other", found!.Key.Title);
    }

    [Fact]
    public void ATitleNeedsTheBillingAndTheYearToAgree()
    {
        var found = AlbumMatch.Find(Rows(Other, Rumours with { Barcode = null }), KeyOf, "Rumours", "Fleetwood Mac", [], 1977, null, [], out var how);

        Assert.Equal("title", how);
        Assert.Equal("Rumours", found!.Key.Title);
    }

    [Fact]
    public void NoBillingIsNothingToCheckATitleAgainst()
    {
        var found = AlbumMatch.Find(Rows(Rumours with { Barcode = null }), KeyOf, "Rumours", null, [], 1977, null, [], out _);

        Assert.Null(found);
    }

    [Fact]
    public void AnotherEditionsBarcodeCountsOnlyUnderTheSameTitle()
    {
        var sold = new AlbumKey("Bad", "Michael Jackson", "2017-01-01", "5099748");
        var anniversary = new AlbumKey("Bad 25th Anniversary", "Michael Jackson", "2012-01-01", "5099749");

        Assert.Equal(sold, AlbumMatch.Find(Rows(sold), KeyOf, "Bad", null, [], 1987, null, ["5099748"], out var how)!.Key);
        Assert.Equal("another edition's barcode", how);
        Assert.Null(AlbumMatch.Find(Rows(anniversary), KeyOf, "Bad", null, [], 1987, null, ["5099749"], out _));
    }
}
