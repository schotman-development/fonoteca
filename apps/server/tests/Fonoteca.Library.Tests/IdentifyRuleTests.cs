using Fonoteca.Library.Identify;
using Fonoteca.Sdk.MusicBrainz;

namespace Fonoteca.Library.Tests;

public sealed class IdentifyRuleTests
{
    private static FolderFile File(string id, double seconds, int track = 0, int disc = 0, string? title = null) =>
        new(id, title ?? id, TimeSpan.FromSeconds(seconds), disc, track);

    private static MusicBrainzMedium Disc(int position, params int?[] lengthsMs) =>
        new(position, "CD", null, [.. lengthsMs.Select((length, index) => new MusicBrainzTrack(index + 1, null, $"Track {index + 1}", length, null))]);

    private static MusicBrainzRelease Release(string? date, string? artist, params MusicBrainzMedium[] media) =>
        new(Guid.NewGuid(), "B.B. King's Blues Summit 100", null, null, artist, null, date, null, null, media);

    [Fact]
    public void AFileFitsWithinTwoSecondsOfItsTrackAndNotAMomentLonger()
    {
        var fit = FolderFit.Lay([File("a", 268), File("b", 152), File("c", 100)], Disc(1, 267_000, 150_000, 97_999));

        Assert.Equal([true, true, false], fit.Seats.Select(seat => seat.Fits));
        Assert.Equal(2, fit.FitCount);
    }

    [Fact]
    public void AFileOrATrackWithNoLengthIsNeverAFit()
    {
        var unknownFile = new FolderFile("a", "a", null, 0, 0);

        Assert.Equal(0, FolderFit.Lay([unknownFile, File("b", 10)], Disc(1, 10_000, null)).FitCount);
    }

    [Fact]
    public void FilesAreSeatedByTheirTrackTagsWhereEveryOneHasItsOwnAndByOrderOtherwise()
    {
        var medium = Disc(1, 10_000, 20_000);

        var byTags = FolderFit.Lay([File("later", 20, track: 2), File("first", 10, track: 1)], medium);
        var byOrder = FolderFit.Lay([File("a", 10, track: 1), File("b", 20, track: 1)], medium);

        Assert.Equal([2, 1], byTags.Seats.Select(seat => seat.Position));
        Assert.Equal([1, 2], byOrder.Seats.Select(seat => seat.Position));
        Assert.Equal(2, byTags.FitCount);
    }

    [Fact]
    public void AFileBeyondTheDiscHasNoTrack()
    {
        var fit = FolderFit.Lay([File("a", 10), File("b", 20)], Disc(1, 10_000));

        Assert.Null(fit.Seats[1].Track);
        Assert.False(fit.Seats[1].Fits);
    }

    [Fact]
    public void TheDiscTheFilesFitBestIsChosenAndAWantedDiscIsTakenAsAsked()
    {
        var media = new[] { Disc(1, 100_000, 100_000), Disc(2, 10_000, 20_000) };
        var files = new[] { File("a", 10), File("b", 20) };

        Assert.Equal(2, FolderFit.Choose(files, media, null)!.Medium.Position);
        Assert.Equal(1, FolderFit.Choose(files, media, 1)!.Medium.Position);
        Assert.Null(FolderFit.Choose(files, media, 3));
        Assert.Null(FolderFit.Choose(files, [], null));
    }

    [Fact]
    public void ATieGoesToTheDiscTheTagsNameElseTheFirst()
    {
        var media = new[] { Disc(1, 10_000), Disc(2, 10_000) };

        Assert.Equal(2, FolderFit.Choose([File("a", 10, disc: 2)], media, null)!.Medium.Position);
        Assert.Equal(1, FolderFit.Choose([File("a", 10)], media, null)!.Medium.Position);
    }

    [Theory]
    [InlineData("Ain't Nobody Home", "Ain’t Nobody Home", true)]
    [InlineData("Bad Case Of Love", "Bad Case of Love", true)]
    [InlineData("Nightlife", "Night Life", true)]
    [InlineData("Think It Over", "Think It Over", false)]
    [InlineData(" Think It Over ", "Think It Over", false)]
    public void ATitleIsCorrectedWhereTheAlbumSpellsItOtherwise(string file, string album, bool isCorrected) =>
        Assert.Equal(isCorrected, TitleChange.IsCorrected(file, album));

    [Fact]
    public void ADecomposedAccentIsTheSameTitleAsTheComposedOne() =>
        Assert.False(TitleChange.IsCorrected("Café", "Café"));

    [Fact]
    public void TheFolderIsNamedForTheArtistAlbumAndYearWithADiscFolderOnlyForSeveralDiscs()
    {
        Assert.Equal("Joe Bonamassa/Blues Summit (2026)/Disc 2", FilingLayout.FolderFor("Joe Bonamassa", "Blues Summit", 2026, 2, 2));
        Assert.Equal("Miles Davis/Kind of Blue", FilingLayout.FolderFor("Miles Davis", "Kind of Blue", null, 1, 1));
    }

    [Fact]
    public void ANameKeepsWhatAFileSystemForbidsOutOfTheFolder()
    {
        Assert.Equal("AC_DC/Who Made Who_ (1986)", FilingLayout.FolderFor("AC/DC", "Who Made Who?", 1986, 1, 1));
        Assert.Equal("Unknown Artist/Unknown Album", FilingLayout.FolderFor(" ... ", null, null, 1, 1));
    }

    [Fact]
    public void ATagSearchNamesTheAlbumAndTheArtistAndEscapesWhatLuceneReads()
    {
        Assert.Equal("release:\"Blues \\\"Summit\\\"\" AND artist:\"Joe\"", ReleaseQuery.ForTags("Blues \"Summit\"", "Joe"));
        Assert.Equal("release:\"Blues\"", ReleaseQuery.ForTags("Blues", " "));
        Assert.Null(ReleaseQuery.ForTags(null, "Joe"));
    }

    [Fact]
    public void TypedWordsMustAllBeInTheTitleOrTheArtist()
    {
        Assert.Equal("(release:blues OR artist:blues) AND (release:summit\\! OR artist:summit\\!)", ReleaseQuery.ForWords("  blues summit! "));
        Assert.Null(ReleaseQuery.ForWords("   "));
    }

    [Fact]
    public void ThePlanSaysWhatFilingChangesAndCountsTheCorrectedTitles()
    {
        var release = Release("2026-03-01", "Joe Bonamassa", Disc(1, 10_000), Disc(2, 10_000, 20_000));
        var files = new[] { File("a", 10, title: "track 1"), File("b", 50, title: "Track 2") };
        var fit = FolderFit.Choose(files, release.Media, 2)!;

        var plan = FilingPlans.Build("Downloads/Blues", new("Blues", null, null, 2), release, fit, new HashSet<string>());

        Assert.Equal("Joe Bonamassa/B.B. King's Blues Summit 100 (2026)/Disc 2", plan.ToFolder);
        Assert.Equal(2, plan.Disc);
        Assert.Equal(2, plan.DiscCount);
        Assert.Equal(2, plan.DiscFrom);
        Assert.Equal(("Blues", "B.B. King's Blues Summit 100"), (plan.Album.From, plan.Album.To));
        Assert.Null(plan.Year.From);
        Assert.Equal(2026, plan.Year.To);
        Assert.Equal((2, 1, 0), (plan.FilesGainingIds, plan.TitlesCorrected, plan.UnseatedFiles));
        Assert.Equal([true, false], plan.Titles.Select(row => row.Fits));
    }

    [Fact]
    public void AFileLeftOutIsNeitherTitledNorGivenIdsAndAFileWithNoTrackIsCountedUnseated()
    {
        var release = Release("1959", "Miles", Disc(1, 10_000));
        var files = new[] { File("a", 10), File("extra", 20) };
        var fit = FolderFit.Choose(files, release.Media, null)!;

        var open = FilingPlans.Build("F", new(null, null, null, null), release, fit, new HashSet<string>());
        var settled = FilingPlans.Build("F", new(null, null, null, null), release, fit, new HashSet<string> { "extra" });

        Assert.Equal((1, 1), (open.FilesGainingIds, open.UnseatedFiles));
        Assert.Equal((1, 0), (settled.FilesGainingIds, settled.UnseatedFiles));
        Assert.True(settled.Titles[1].IsLeftOut);
    }

    [Theory]
    [InlineData("1969", 1969)]
    [InlineData("1969-09-26", 1969)]
    [InlineData("69", null)]
    [InlineData(null, null)]
    [InlineData("abcd", null)]
    public void TheYearOfAPartialDateIsItsFirstFourDigits(string? date, int? year) =>
        Assert.Equal(year, FilingPlans.YearOf(date));
}
