using Fonoteca.Library.Organise;
using Fonoteca.Library.Writing;

namespace Fonoteca.Library.Tests;

public sealed class WritingRuleTests
{
    private static TagSet Tags(params (TagField Field, string[] Values)[] fields) =>
        new(fields.ToDictionary(each => each.Field, each => (IReadOnlyList<string>)each.Values));

    private static TagPlan Plan(TagSet current, TagSet edit) => TagPlanner.Plan([("so-1", "a/b.flac", current, edit)]);

    [Fact]
    public void OnlyWhatDiffersIsPlannedAndAFileAlreadySayingItIsLeftOut()
    {
        var current = Tags((TagField.Title, ["Old"]), (TagField.Album, ["Kind"]));
        var edit = Tags((TagField.Title, ["New"]), (TagField.Album, ["Kind"]), (TagField.Genre, ["Jazz", "Cool Jazz"]));

        var file = Assert.Single(Plan(current, edit).Files);

        Assert.Equal([TagField.Title, TagField.Genre], file.Changes.Select(change => change.Field));
        Assert.Equal(["Old"], file.Changes[0].From);
        Assert.Equal(["New"], file.Changes[0].To);
        Assert.True(Plan(current, current).IsEmpty);
    }

    [Fact]
    public void AFieldLeftOutOfTheEditIsLeftAloneAndAnEmptyOneRemovesIt()
    {
        var current = Tags((TagField.Title, ["Old"]), (TagField.Comment, ["note"]));

        var change = Assert.Single(Assert.Single(Plan(current, Tags((TagField.Comment, []))).Files).Changes);

        Assert.Equal(TagField.Comment, change.Field);
        Assert.Empty(change.To);
    }

    [Fact]
    public void BlankAndRepeatedValuesAreNotAChangeAndAYearAndItsFirstOfJanuaryAreOne()
    {
        var current = Tags((TagField.Genre, ["Jazz"]), (TagField.Date, ["2022"]));
        var edit = Tags((TagField.Genre, [" Jazz ", "", "Jazz"]), (TagField.Date, ["2022-01-01"]));

        Assert.True(Plan(current, edit).IsEmpty);
    }

    [Theory]
    [InlineData(TagField.Track, "0")]
    [InlineData(TagField.Track, "x")]
    [InlineData(TagField.Disc, "-1")]
    [InlineData(TagField.Date, "2022-13-01")]
    [InlineData(TagField.Date, "22")]
    [InlineData(TagField.ReleaseId, "not an id")]
    [InlineData(TagField.Title, "two\nlines")]
    public void AnEditNoFileCanTakeIsRefusedWithAReason(TagField field, string value) =>
        Assert.NotNull(TagPlanner.Refusal(Tags((field, [value]))));

    [Fact]
    public void ASingleValuedFieldTakesOneValueAndTheBillingSeveral()
    {
        Assert.NotNull(TagPlanner.Refusal(Tags((TagField.Title, ["a", "b"]))));
        Assert.Null(TagPlanner.Refusal(Tags((TagField.Genre, ["a", "b"]), (TagField.Artist, ["x", "y"]), (TagField.Date, ["2022-05-17"]))));
    }

    [Fact]
    public void ThePlanSaysWhatChangedOnHowManyFiles()
    {
        var plan = TagPlanner.Plan(
        [
            ("so-1", "a", Tags(), Tags((TagField.Genre, ["Jazz"]), (TagField.Title, ["One"]))),
            ("so-2", "b", Tags(), Tags((TagField.Genre, ["Jazz"]))),
        ]);

        Assert.Equal("Title on 1 file; Genre on 2 files", plan.Describe());
    }

    [Fact]
    public void AFileEditIsLaidOverTheAlbumsAndKeepsTheRest()
    {
        var merged = Tags((TagField.Album, ["A"]), (TagField.Title, ["x"])).Over(Tags((TagField.Title, ["y"])));

        Assert.Equal(["A"], merged.Get(TagField.Album));
        Assert.Equal(["y"], merged.Get(TagField.Title));
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("..", false)]
    [InlineData(".hidden.flac", false)]
    [InlineData("a/b.flac", false)]
    [InlineData("a\\b.flac", false)]
    [InlineData("tab\there", false)]
    [InlineData("trailing.", false)]
    [InlineData("01 - So What.flac", true)]
    [InlineData("Why: a colon is fine on a disk.flac", true)]
    public void AChosenNameIsRefusedWhereADiskOrTheScanCouldNotKeepIt(string name, bool isFit) =>
        Assert.Equal(isFit, FileNames.Refusal(name) is null);

    [Theory]
    [InlineData("../../etc/passwd", "passwd")]
    [InlineData("C:\\music\\a:b.flac", "a_b.flac")]
    [InlineData("..hidden.flac", "hidden.flac")]
    [InlineData("", "upload")]
    [InlineData("...", "upload")]
    public void AnUploadedNameKeepsTheLastSegmentAndNothingADiskForbids(string given, string expected) =>
        Assert.Equal(expected, FileNames.Sanitised(given));

    [Fact]
    public void ALongUploadedNameIsCutInBytesAndKeepsItsExtension()
    {
        var name = FileNames.Sanitised(new string('音', 100) + ".flac");

        Assert.EndsWith(".flac", name);
        Assert.True(System.Text.Encoding.UTF8.GetByteCount(name) <= 200);
    }
}
