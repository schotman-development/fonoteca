using Fonoteca.Library.Duplicates;
using Fonoteca.Library.Incomplete;
using Fonoteca.Library.Index;
using Fonoteca.Library.Needs;
using Fonoteca.Library.Quality.Integrity;
using Fonoteca.Sdk.MusicBrainz;

namespace Fonoteca.Library.Tests;

public sealed class NeedsYouRuleTests
{
    private const string Recording = "aaaaaaaa-0000-0000-0000-000000000001";

    private static CopyFound Copy(string path, string recording = Recording, string album = "kind of blue", int root = 1) =>
        new(path, root, path, recording, album, "So What", "Miles", album, "FLAC", 1, null);

    [Fact]
    public void TheSameRecordingOfTheSameAlbumInTwoFoldersIsADuplicate()
    {
        var groups = DuplicateRule.Groups([Copy("A/Kind/01.flac"), Copy("B/Kind/01.flac")]);

        var group = Assert.Single(groups);
        Assert.Equal(["A/Kind/01.flac", "B/Kind/01.flac"], group.Copies.Select(copy => copy.Id));
    }

    [Fact]
    public void ASongOnItsAlbumAndAgainOnABestOfIsTwoRecordsNotADuplicate() =>
        Assert.Empty(DuplicateRule.Groups([Copy("A/Kind/01.flac"), Copy("B/Best/05.flac", album: "best of")]));

    [Fact]
    public void TwoCopiesInOneFolderAreNotAskedAbout() =>
        Assert.Empty(DuplicateRule.Groups([Copy("A/Kind/01.flac"), Copy("A/Kind/01 copy.flac")]));

    [Fact]
    public void ADiscSubfolderIsTheAlbumsOwnFolder() =>
        Assert.Empty(DuplicateRule.Groups([Copy("A/Kind/CD1/01.flac"), Copy("A/Kind/CD2/01.flac")]));

    [Fact]
    public void TheSameFolderNameInAnotherRootIsAnotherFolder() =>
        Assert.Single(DuplicateRule.Groups([Copy("A/Kind/01.flac"), Copy("A/Kind/01.flac", root: 2)]));

    [Fact]
    public void TheQuestionKeepsItsIdWhateverOrderTheCopiesComeIn()
    {
        var one = DuplicateRule.Groups([Copy("A/01.flac"), Copy("B/01.flac")]).Single();
        var other = DuplicateRule.Groups([Copy("B/01.flac"), Copy("A/01.flac")]).Single();

        Assert.Equal(one.Id, other.Id);
        Assert.Equal(one.Basis, other.Basis);
    }

    private static MusicBrainzMedium Medium(int position, int tracks) =>
        new(position, "CD", null, [.. Enumerable.Range(1, tracks).Select(track => new MusicBrainzTrack(track, null, "T" + track, 1000, null))]);

    [Fact]
    public void ATrackNumberedInTheEditionAndNotHeldIsMissing()
    {
        var shortfall = IncompleteRule.Judge([Medium(1, 3)], [(1, 1), (1, 3)])!;

        Assert.Equal(3, shortfall.Expected);
        Assert.Equal(2, shortfall.Held);
        Assert.Equal([2], shortfall.Missing.Select(track => track.Position));
    }

    [Fact]
    public void AnAlbumHoldingEveryTrackIsComplete() =>
        Assert.Null(IncompleteRule.Judge([Medium(1, 2)], [(1, 1), (1, 2), (1, 2)]));

    [Fact]
    public void ADiscIsPartOfATracksPlace()
    {
        var shortfall = IncompleteRule.Judge([Medium(1, 2), Medium(2, 2)], [(1, 1), (1, 2), (2, 1)])!;

        var missing = Assert.Single(shortfall.Missing);
        Assert.Equal((2, 2), (missing.Disc, missing.Position));
    }

    [Fact]
    public void FilesWithNoTrackNumbersAreOnlyCountedAndNoTrackIsNamedMissing()
    {
        var short_ = IncompleteRule.Judge([Medium(1, 3)], [(0, 0), (0, 0)])!;

        Assert.Empty(short_.Missing);
        Assert.Equal((3, 2), (short_.Expected, short_.Held));
        Assert.Null(IncompleteRule.Judge([Medium(1, 2)], [(0, 0), (0, 0)]));
    }

    [Fact]
    public void ASingleMediumTakesAFileWithNoDiscTagForDiscOne() =>
        Assert.Null(IncompleteRule.Judge([Medium(1, 2)], [(0, 1), (0, 2)]));

    [Fact]
    public void AnEditionWithNoTracksSaysNothingIsMissing() => Assert.Null(IncompleteRule.Judge([], [(1, 1)]));

    [Theory]
    [InlineData(0, "", null)]
    [InlineData(0, "  Invalid data found  \n", "Invalid data found")]
    [InlineData(1, "", "The decoder stopped with exit code 1.")]
    public void ADecodeIsDamagedWhereTheDecoderSaidSomethingOrFailed(int exit, string errors, string? expected) =>
        Assert.Equal(expected, IntegrityRule.Damage(exit, errors));

    [Fact]
    public void AMessageIsCutAtFiveHundredCharacters() =>
        Assert.Equal(500, IntegrityRule.Damage(0, new string('x', 5000))!.Length);

    [Fact]
    public void AChangedFileOrOneNeverCheckedIsCheckedAgain()
    {
        var at = DateTimeOffset.UnixEpoch;
        var done = new IntegrityRow { SongKey = "k", Size = 10, Modified = at, IsDamaged = false, CheckedUtc = at };

        Assert.True(IntegrityRule.IsStale(null, 10, at));
        Assert.True(IntegrityRule.IsStale(done, 11, at));
        Assert.True(IntegrityRule.IsStale(done, 10, at.AddSeconds(1)));
        Assert.False(IntegrityRule.IsStale(done, 10, at));
    }

    private sealed record Item(string Id, string Title) : IQuestion;

    [Fact]
    public void AQuestionKnowsItsNeighboursByIdAndTheQueueIsSortedByTitleThenId()
    {
        var sorted = Queue.Sorted([new Item("c", "Béla"), new Item("b", "Zed"), new Item("a", "bela")]);

        Assert.Equal(["a", "c", "b"], sorted.Select(item => item.Id));
        var place = Queue.Place(sorted, "c")!;
        Assert.Equal((2, 3, "a", "b"), (place.Position, place.Total, place.PreviousId, place.NextId));
        Assert.Null(Queue.Place(sorted, "a")!.PreviousId);
        Assert.Null(Queue.Place(sorted, "b")!.NextId);
        Assert.Null(Queue.Place(sorted, "missing"));
    }
}
