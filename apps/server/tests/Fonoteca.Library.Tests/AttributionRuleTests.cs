using System.Security.Cryptography;
using System.Text;
using Fonoteca.Library.Attribution;

namespace Fonoteca.Library.Tests;

/// <summary>
/// The rules that decide which album a folder is and whether a pressing of it is proven. Lengths are in
/// milliseconds because a track list of whole seconds proves nothing, and a fixture that forgot that would test
/// the refusal rather than the rule.
/// </summary>
public sealed class AttributionRuleTests
{
    private const double Coverage = 0.25;

    private static readonly Guid Group = Guid.Parse("aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa");
    private static readonly Guid OtherGroup = Guid.Parse("bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb");

    private static readonly (string Name, int? Ms)[] Album = [("a", 180_437), ("b", 240_120), ("c", 200_880)];

    private static Guid Named(string name, byte salt)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(name));
        bytes[0] = salt;
        return new Guid(bytes.AsSpan(0, 16));
    }

    private static Guid Id(string name) => Named(name, 0xA1);

    private static Guid Recording(string name) => Named(name, 0x2E);

    private static Pressing Release(string id, (string Name, int? Ms)[] tracks, Guid? group = null, string status = "Official", string? format = "CD") =>
        new(
            Id(id),
            group ?? Group,
            status,
            [new PrintedMedium(1, format)],
            [.. tracks.Select((track, index) => new PrintedTrack(
                1,
                index + 1,
                (index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture),
                track.Name,
                track.Ms is { } ms ? TimeSpan.FromMilliseconds(ms) : null,
                Recording(track.Name)))]);

    private static (string Name, int? Ms)[] Filler(string prefix, int count) =>
        [.. Enumerable.Range(0, count).Select(index => ($"{prefix}-{index}", (int?)200_437))];

    private static FolderSong File(
        string name,
        int ms,
        IReadOnlyCollection<Pressing> candidates,
        int? track = null,
        IReadOnlySet<Guid>? linked = null,
        FileAudio? audio = null,
        string? path = null) =>
        new(
            name,
            path ?? $"Artist/Album/{name}.flac",
            Recording(name),
            candidates.Where(release => release.Tracks.Any(printed => printed.Recording == Recording(name))).Select(release => release.ReleaseGroupId!.Value).ToHashSet(),
            linked ?? new HashSet<Guid>(),
            TimeSpan.FromMilliseconds(ms),
            audio,
            null,
            track);

    private static FolderSong Unidentified(string name) =>
        new(name, $"Artist/Album/{name}.flac", null, new HashSet<Guid>(), new HashSet<Guid>(), null, null, null, null);

    private static FolderDecision Decide(IReadOnlyList<FolderSong> files, IReadOnlyCollection<Pressing> candidates, Guid? byHand = null) =>
        ReleaseAttribution.Decide(files, candidates, byHand, gatherComplete: true, Coverage);

    private static IReadOnlyList<FolderSong> RightFiles(IReadOnlyCollection<Pressing> candidates) =>
        [File("a", 180_440, candidates), File("b", 240_110, candidates), File("c", 200_900, candidates)];

    [Fact]
    public void AnAlbumWhoseTracksAreAllPresentAndMatchIsProvenAndSeated()
    {
        Pressing[] candidates = [Release("album", Album)];

        var decision = Decide(RightFiles(candidates), candidates);

        Assert.Equal(Group, decision.Album);
        Assert.Equal(Id("album"), decision.Edition?.Id);
        Assert.All(decision.Files, file => Assert.Equal(AttributionOutcome.Attributed, file.Outcome));
        Assert.Equal([1, 2, 3], decision.Files.Select(file => file.Slot?.Position));
    }

    [Fact]
    public void AFileTheAlbumDoesNotPrintStaysWithTheFolderAndNoPressingIsClaimed()
    {
        Pressing[] candidates = [Release("album", Album), Release("compilation", [.. Album, ("d", 190_000), .. Filler("comp", 8)], OtherGroup)];
        FolderSong[] files = [File("a", 180_437, candidates), File("b", 240_120, candidates), File("c", 200_880, candidates), File("d", 190_000, candidates)];

        var decision = Decide(files, candidates);

        Assert.Equal(Group, decision.Album);
        Assert.Equal(
            [AttributionOutcome.GroupOnly, AttributionOutcome.GroupOnly, AttributionOutcome.GroupOnly, AttributionOutcome.OnNoEdition],
            decision.Files.Select(file => file.Outcome));
        Assert.Null(decision.Edition);
    }

    [Fact]
    public void ABoxSetAndACompilationDoNotSwallowTheAlbumTheyReprint()
    {
        var album = Enumerable.Range(0, 10).Select(n => ($"t{n}", (int?)(200_437 + n))).ToArray();
        Pressing[] candidates =
        [
            Release("album", album),
            Release("box", [.. album, .. Filler("box", 66)], OtherGroup),
            Release("hits", [.. album, .. Filler("hits", 17)], Guid.Parse("cccccccc-cccc-4ccc-8ccc-cccccccccccc")),
        ];
        var files = album.Select(track => File(track.Item1, track.Item2!.Value, candidates)).ToList();

        var decision = Decide(files, candidates);

        Assert.Equal(Group, decision.Album);
        Assert.Equal(Id("album"), decision.Edition?.Id);
    }

    [Fact]
    public void ASingleDoesNotOutrankTheAlbumItWasLiftedFrom()
    {
        var album = Enumerable.Range(0, 10).Select(n => ($"t{n}", (int?)(200_437 + n))).ToArray();
        Pressing[] candidates = [Release("album", album), Release("single", [album[2], album[3]], OtherGroup)];

        Assert.Equal(Group, Decide([.. album.Select(track => File(track.Item1, track.Item2!.Value, candidates))], candidates).Album);
    }

    [Fact]
    public void OnlyTheEditionWithinAHundredMillisecondsOnEveryTrackIsProven()
    {
        Pressing[] candidates = [Release("remaster", Album), Release("original", [("a", 182_437), ("b", 242_120), ("c", 202_880)])];

        var decision = Decide(RightFiles(candidates), candidates);

        Assert.Equal(Id("remaster"), decision.Edition?.Id);
        Assert.Equal(1, decision.EditionsProven);
    }

    [Fact]
    public void TwoEditionsThatBothProveLeaveOnlyTheAlbumAndAPseudoReleaseDoesNotCount()
    {
        Pressing[] twoCds = [Release("uk", Album), Release("us", Album)];
        var tied = Decide(RightFiles(twoCds), twoCds);

        Assert.Equal(Group, tied.Album);
        Assert.Null(tied.Edition);
        Assert.Equal(2, tied.EditionsProven);
        Assert.All(tied.Files, file => Assert.Null(file.Slot));

        Pressing[] withCopy = [Release("cd", Album), Release("latin", Album, status: "Pseudo-Release")];
        var single = Decide(RightFiles(withCopy), withCopy);

        Assert.Equal(Id("cd"), single.Edition?.Id);
        Assert.Equal(1, single.EditionsProven);
    }

    [Fact]
    public void OneTrackFifteenSecondsOutLeavesOnlyTheAlbumWhereAMeanWouldHavePassed()
    {
        var album = Enumerable.Range(0, 12).Select(n => ($"t{n}", (int?)(200_437 + n))).ToArray();
        Pressing[] candidates = [Release("album", album)];
        var files = album.Select((track, n) => File(track.Item1, track.Item2!.Value + (n == 5 ? 15_000 : 0), candidates)).ToList();

        var decision = Decide(files, candidates);

        Assert.Equal(Group, decision.Album);
        Assert.Null(decision.Edition);
    }

    [Fact]
    public void ATrackCountThatIsNotTheFoldersFileCountProvesNothing()
    {
        Pressing[] candidates = [Release("album", [.. Album, ("d", 150_111)])];

        Assert.Null(Decide(RightFiles(candidates), candidates).Edition);
    }

    [Fact]
    public void LengthsKnownOnlyToTheSecondOrNotAtAllProveNothing()
    {
        Pressing[] whole = [Release("album", [("a", 180_000), ("b", 240_000), ("c", 201_000)])];
        FolderSong[] exact = [File("a", 180_000, whole), File("b", 240_000, whole), File("c", 201_000, whole)];

        Assert.Null(Decide(exact, whole).Edition);

        Pressing[] unknown = [Release("album", [("a", null), ("b", 240_120), ("c", 200_880)])];

        Assert.Null(Decide([File("a", 180_437, unknown), File("b", 240_120, unknown), File("c", 200_880, unknown)], unknown).Edition);
    }

    [Fact]
    public void AFolderMostlySomethingElseIsAQuestionAndOneMostlyTheAlbumIsTheAlbum()
    {
        var album = Enumerable.Range(0, 6).Select(n => ($"t{n}", (int?)(200_437 + n))).ToArray();
        Pressing[] candidates = [Release("album", album)];

        List<FolderSong> Folder(int onAlbum, int others) =>
        [
            .. album.Take(onAlbum).Select(track => File(track.Item1, track.Item2!.Value, candidates)),
            .. Enumerable.Range(0, others).Select(n => File($"stray{n}", 100_000, candidates)),
        ];

        Assert.Equal(Group, Decide(Folder(6, 5), candidates).Album);

        var refused = Decide(Folder(5, 5), candidates);
        Assert.Null(refused.Album);
        Assert.Equal(Group, refused.Proposed);
    }

    [Fact]
    public void AnUnidentifiedFileCountsTowardsTheFolderButGetsNoDecision()
    {
        Pressing[] candidates = [Release("album", Album)];

        var decision = Decide([File("a", 180_437, candidates), File("b", 240_120, candidates), Unidentified("x"), Unidentified("y")], candidates);

        Assert.Null(decision.Album);
        Assert.Equal(2, decision.Files.Count);
    }

    [Fact]
    public void ATieAcrossTwoDifferentAlbumsIsRefusedAndARecordingOnNoCandidateIsToldApart()
    {
        Pressing[] tie = [Release("one", Album), Release("other", Album, OtherGroup)];
        var tied = Decide(RightFiles(tie), tie);

        Assert.Null(tied.Album);
        Assert.All(tied.Files, file => Assert.Equal(AttributionOutcome.NoConfidentFit, file.Outcome));

        Pressing[] anthology = [Release("anthology", [("a", 180_437), .. Filler("anth", 39)])];
        var poor = Decide([File("a", 180_437, anthology), File("nowhere", 200_000, anthology)], anthology);

        Assert.Equal([AttributionOutcome.NoConfidentFit, AttributionOutcome.NoCandidate], poor.Files.Select(file => file.Outcome));
    }

    [Fact]
    public void AStandaloneSingleIsProvenDespiteBeingOneFile()
    {
        Pressing[] candidates = [Release("single", [("a", 180_437)])];

        Assert.Equal(Id("single"), Decide([File("a", 180_437, candidates)], candidates).Edition?.Id);
    }

    [Fact]
    public void TheAnswerDoesNotDependOnTheOrderTheCandidatesArriveIn()
    {
        Pressing[] candidates = [Release("uk", Album), Release("us", Album), Release("compilation", [.. Album, .. Filler("comp", 8)], OtherGroup)];
        var files = RightFiles(candidates);

        var forward = Decide(files, candidates);
        var reversed = Decide(files, [.. candidates.Reverse()]);

        Assert.Equal((forward.Album, forward.EditionsProven), (reversed.Album, reversed.EditionsProven));
        Assert.Equal(forward.Files, reversed.Files);
    }

    [Fact]
    public void AnAlbumChosenByHandIsKeptAndOnlyTheEditionIsProved()
    {
        Pressing[] candidates = [Release("album", Album), Release("theirs", Album, OtherGroup)];

        var decision = Decide(RightFiles(candidates), candidates, byHand: OtherGroup);

        Assert.Equal(OtherGroup, decision.Album);
        Assert.Equal(Id("theirs"), decision.Edition?.Id);
    }

    [Fact]
    public void AFileIdentifiedAsAnotherTakeTakesTheAlbumsRecordingItsClusterNames()
    {
        Pressing[] candidates = [Release("album", Album)];
        FolderSong[] files =
        [
            File("a", 180_437, candidates),
            File("b", 240_120, candidates),
            File("take", 200_880, candidates, linked: new HashSet<Guid> { Recording("c"), Recording("elsewhere") }),
        ];

        var take = Decide(files, candidates).Files.Single(file => file.File == "take");

        Assert.Equal(Recording("c"), take.Recording);
        Assert.Equal(AttributionOutcome.Attributed, take.Outcome);
    }

    [Theory]
    [InlineData(203_881)]
    [InlineData(197_879)]
    public void ATakeMoreThanThreeSecondsFromTheGapIsNotSubstituted(int ms)
    {
        Pressing[] candidates = [Release("album", Album)];
        FolderSong[] files =
        [
            File("a", 180_437, candidates),
            File("b", 240_120, candidates),
            File("take", ms, candidates, linked: new HashSet<Guid> { Recording("c") }),
        ];

        var take = Decide(files, candidates).Files.Single(file => file.File == "take");

        Assert.Equal(Recording("take"), take.Recording);
        Assert.Equal(AttributionOutcome.OnNoEdition, take.Outcome);
    }

    [Fact]
    public void ATakeIsNotSubstitutedOntoATrackAnotherFileHoldsOrTwoTakesWantTogether()
    {
        Pressing[] candidates = [Release("album", Album)];
        var linked = new HashSet<Guid> { Recording("c") };

        var held = Decide([.. RightFiles(candidates), File("take", 200_880, candidates, linked: linked)], candidates);
        Assert.Equal(Recording("take"), held.Files.Single(file => file.File == "take").Recording);

        var twice = Decide(
            [File("a", 180_437, candidates), File("b", 240_120, candidates), File("t1", 200_880, candidates, linked: linked), File("t2", 200_881, candidates, linked: linked)],
            candidates);
        Assert.DoesNotContain(twice.Files, file => file.Recording == Recording("c"));
    }

    [Fact]
    public void ATaggedOrderEveryEditionContradictsIsAQuestionWithoutAProvenPressingAndStandsBesideOne()
    {
        Pressing[] candidates = [Release("album", Album)];

        var unproven = Decide(
            [File("a", 181_437, candidates, track: 3), File("b", 241_120, candidates, track: 2), File("c", 201_880, candidates, track: 1)],
            candidates);
        Assert.Null(unproven.Album);
        Assert.Equal(FolderOrderOutcome.Contradicted, unproven.Order);
        Assert.All(unproven.Files, file => Assert.Equal(AttributionOutcome.OrderContradicted, file.Outcome));

        var proven = Decide(
            [File("a", 180_437, candidates, track: 3), File("b", 240_120, candidates, track: 2), File("c", 200_880, candidates, track: 1)],
            candidates);
        Assert.Equal(Id("album"), proven.Edition?.Id);
        Assert.Equal(FolderOrderOutcome.Contradicted, proven.Order);
    }

    [Fact]
    public void ALosslessFileNoCompactDiscCouldHoldIsNeverProvenToBeOneButIsToADigitalRelease()
    {
        var hiRes = new FileAudio(true, 24, 96_000, TimeSpan.FromMilliseconds(180_437));
        Pressing[] cd = [Release("cd", [("a", 180_437)])];
        Pressing[] digital = [Release("digital", [("a", 180_437)], format: "Digital Media")];
        Pressing[] sacd = [Release("sacd", [("a", 180_437)], format: "Hybrid SACD")];

        Assert.Null(Decide([File("a", 180_437, cd, audio: hiRes)], cd).Edition);
        Assert.NotNull(Decide([File("a", 180_437, sacd, audio: hiRes)], sacd).Edition);
        Assert.True(EditionProof.MayBeCompactDisc(null));
        Assert.True(EditionProof.MayBeCompactDisc("SHM-CD"));
        Assert.False(EditionProof.MayBeCompactDisc("Hybrid SACD"));
        Assert.True(EditionProof.MayBeCompactDisc("Hybrid SACD (CD layer)"));
        Assert.False(EditionProof.MayBeCompactDisc("Digital Media"));
        Assert.NotNull(Decide([File("a", 180_437, digital, audio: hiRes)], digital).Edition);
    }

    [Fact]
    public void ACdRipsLengthMustBeWholeSectorsAndLossyAudioOrAnUnprobedFileSaysNothing()
    {
        // 588 samples a sector at 44.1 kHz: 10 sectors is exactly 5880 samples, 5881 is not a sector boundary.
        static FileAudio Flac(long samples) => new(true, 16, 44_100, TimeSpan.FromSeconds(samples / 44_100d));

        Assert.False(EditionProof.ContradictsCompactDisc(Flac(588 * 10_000)));
        Assert.True(EditionProof.ContradictsCompactDisc(Flac((588 * 10_000) + 1)));
        Assert.False(EditionProof.ContradictsCompactDisc(new FileAudio(false, null, 48_000, null)));
        Assert.False(EditionProof.ContradictsCompactDisc(null));
        Assert.False(EditionProof.ContradictsCompactDisc(new FileAudio(true, null, null, null)));
    }

    [Fact]
    public void APlaceholderTrackCountsOnlyWhereAFileHoldsIt()
    {
        var withGap = new Pressing(
            Id("carencro"),
            Group,
            "Official",
            [new PrintedMedium(1, "CD")],
            [
                new PrintedTrack(1, 1, "1", "a", TimeSpan.FromMilliseconds(180_437), Recording("a")),
                new PrintedTrack(1, 2, "2", TrackTitles.Silence, TimeSpan.FromMilliseconds(2_137), Recording("gap")),
                new PrintedTrack(1, 3, "3", "b", TimeSpan.FromMilliseconds(240_120), Recording("b")),
            ]);
        Pressing[] candidates = [withGap];

        var without = Decide([File("a", 180_437, candidates), File("b", 240_120, candidates)], candidates);
        var holding = Decide([File("a", 180_437, candidates), File("gap", 2_137, candidates), File("b", 240_120, candidates)], candidates);

        Assert.Equal(Id("carencro"), without.Edition?.Id);
        Assert.Equal(Id("carencro"), holding.Edition?.Id);
        Assert.Equal([1, 3], without.Files.Select(file => file.Slot?.Position));
        Assert.True(TrackTitles.IsPlaceholder("[data track]"));
        Assert.False(TrackTitles.IsPlaceholder("Silence"));
    }

    [Fact]
    public void FiveEncodingsOfOneSongFillOneSlotAndTheClosestOneTakesIt()
    {
        Pressing[] candidates = [Release("single", [("a", 180_437)])];
        var fit = ReleaseFit.For(candidates[0], [File("far", 0, candidates, path: "x") with { Recording = Recording("a"), Duration = TimeSpan.FromMilliseconds(181_000) }, File("near", 0, candidates) with { Recording = Recording("a"), Duration = TimeSpan.FromMilliseconds(180_450) }])!;

        Assert.Equal("near", Assert.Single(fit.Matches).File);
        Assert.Equal(TimeSpan.FromMilliseconds(13), fit.MeanDrift);
        Assert.Null(ReleaseFit.For(candidates[0], [File("other", 1_000, candidates) with { Recording = Recording("zzz") }]));
    }

    [Fact]
    public void ATaggedOrderEveryEditionPrintsIsCorroboratedAndNumberedNamesAreOnlyEvidenceFor()
    {
        var album = Release("album", Album);
        FolderSong Numbered(string name, string path) => File(name, 1, [album], path: path);

        var tagged = FolderOrder.Check([File("c", 1, [album], track: 3), File("a", 1, [album], track: 1), File("b", 1, [album], track: 2)], [album], true);
        Assert.Equal(FolderOrderOutcome.Corroborated, tagged.Outcome);
        Assert.Equal(["a", "b", "c"], tagged.Order);

        // Names alone, reversed against the edition: never a contradiction, since a folder's spelling is not a claim.
        var named = FolderOrder.Check([Numbered("a", "Album/3 a.flac"), Numbered("b", "Album/2 b.flac"), Numbered("c", "Album/1 c.flac")], [album], true);
        Assert.Equal(FolderOrderOutcome.Uncorroborated, named.Outcome);
        Assert.Equal(["c", "b", "a"], named.Order);

        // A gather that stopped at its cap cannot say every edition disagrees.
        var cut = FolderOrder.Check([File("a", 1, [album], track: 3), File("b", 1, [album], track: 2), File("c", 1, [album], track: 1)], [album], false);
        Assert.Equal(FolderOrderOutcome.Uncorroborated, cut.Outcome);
    }

    [Fact]
    public void TwoEditionsThatDisagreeLeaveNothingToContradictAndTwoFilesBothNumberedOneAreNoOrder()
    {
        var uk = Release("uk", [("a", 1), ("b", 1), ("c", 1)]);
        var us = Release("us", [("c", 1), ("b", 1), ("a", 1)]);
        Pressing[] both = [uk, us];

        var split = FolderOrder.Check([File("a", 1, both, track: 3), File("b", 1, both, track: 2), File("c", 1, both, track: 1)], both, true);
        Assert.Equal(FolderOrderOutcome.Corroborated, split.Outcome);

        // Both say track 1, so the tags are no order and the edition's is taken instead.
        var clash = FolderOrder.Check([File("b", 1, both, track: 1), File("a", 1, both, track: 1)], [uk], true);
        Assert.Equal(FolderOrderOutcome.TakenFromEditions, clash.Outcome);
        Assert.Equal(["a", "b"], clash.Order);
    }

    [Fact]
    public void FilesWithNoOrderOfTheirOwnTakeTheOrderEveryEditionAgreesOnOrNoneWhereTheyDisagree()
    {
        var uk = Release("uk", [("a", 1), ("b", 1), ("c", 1)]);
        FolderSong[] files = [File("c", 1, [uk], path: "Album/c.flac"), File("a", 1, [uk], path: "Album/a.flac"), File("b", 1, [uk], path: "Album/b.flac")];

        var taken = FolderOrder.Check(files, [uk], true);
        Assert.Equal(FolderOrderOutcome.TakenFromEditions, taken.Outcome);
        Assert.Equal(["a", "b", "c"], taken.Order);

        var us = Release("us", [("c", 1), ("b", 1), ("a", 1)]);
        Assert.Equal(FolderOrderOutcome.Uncorroborated, FolderOrder.Check(files, [uk, us], true).Outcome);
        Assert.Empty(FolderOrder.Check(files, [uk, us], true).Order);
    }

    [Fact]
    public void NumbersInANameSortAsNumbersNotAsText()
    {
        Assert.True(string.CompareOrdinal(FolderOrder.SortKey("2 b.flac"), FolderOrder.SortKey("10 a.flac")) < 0);
        Assert.True(string.CompareOrdinal(FolderOrder.SortKey("11 x.flac"), FolderOrder.SortKey("109 x.flac")) < 0);
        Assert.Equal(FolderOrder.SortKey("01 a"), FolderOrder.SortKey("1 a"));
    }

    [Fact]
    public void TheEditionsAreMergedByRecordingWithTheLeadEditionsOrderAndABonusTrackIsMissingOnlyWhereNotHeld()
    {
        var plain = Release("plain", Album);
        var deluxe = Release("deluxe", [("a", 180_437), ("bonus", 100_000), ("b", 240_120), ("c", 200_880)]);
        var held = new HashSet<Guid> { Recording("a"), Recording("b"), Recording("c") };

        var combined = EditionUnion.Combine([plain, deluxe], held);

        Assert.Equal(["a", "b", "c", "bonus"], combined.Select(track => track.Slot.Title));
        Assert.Equal([true, true, true, false], combined.Select(track => track.Held));
        Assert.Equal([Id("plain"), Id("deluxe")], combined[0].On);
        Assert.Equal([Id("deluxe")], combined[3].On);
    }

    [Fact]
    public void AnotherPerformanceOfTheAlbumAddsOnlySongsNewToTheList()
    {
        var studio = Release("studio", Album);
        var renamed = Release("other", [("a2", 190_000), ("fresh", 100_000)]);
        var withTitles = renamed with { Tracks = [.. renamed.Tracks.Select(track => track.Title == "a2" ? track with { Title = "a" } : track)] };

        var combined = EditionUnion.Combine([studio, withTitles], new HashSet<Guid>());

        Assert.Equal(["a", "b", "c", "fresh"], combined.Select(track => track.Slot.Title));
    }

    [Fact]
    public void ARecordingTheClaimedPressingPrintsTwiceKeepsBothPlacesAndAnUnclaimedOneKeepsOne()
    {
        var twice = Release("twice", [("a", 1), ("b", 1), ("a", 1)]);
        var held = new HashSet<Guid> { Recording("a"), Recording("b") };

        Assert.Equal(3, EditionUnion.Combine([twice], held, firstIsClaimed: true).Count);
        Assert.Equal(2, EditionUnion.Combine([twice], held).Count);
    }

    [Fact]
    public void TheNearestEditionIsTheShortestOneHoldingEveryFile()
    {
        var plain = Release("plain", Album);
        var deluxe = Release("deluxe", [.. Album, ("d", 1_000), ("e", 2_000)]);
        var held = new HashSet<Guid> { Recording("a"), Recording("b"), Recording("c") };

        Assert.Equal(Id("plain"), EditionUnion.Nearest([deluxe, plain], held)?.Id);
        Assert.Equal(Id("deluxe"), EditionUnion.Nearest([plain, deluxe], new HashSet<Guid> { Recording("d") })?.Id);
        Assert.Null(EditionUnion.Nearest([], held));
    }
}
