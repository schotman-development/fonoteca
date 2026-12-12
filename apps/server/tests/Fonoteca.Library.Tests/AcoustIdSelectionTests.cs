using Fonoteca.Library.Identify.Recognition;

namespace Fonoteca.Library.Tests;

public sealed class AcoustIdSelectionTests
{
    private static AcoustIdCluster Cluster(double score, params (string Id, int Sources)[] recordings) =>
        new(score, [.. recordings.Select(recording => new AcoustIdRecording(recording.Id, recording.Sources))]);

    [Fact]
    public void AClearWinnerIsIdentified()
    {
        var choice = AcoustIdSelection.Choose([Cluster(0.97, ("a", 5))]);

        Assert.Equal((IdentificationOutcome.Identified, "a"), (choice.Outcome, choice.RecordingId));
    }

    [Fact]
    public void AWeakClusterIsNoMatchAndNothingIsNamed()
    {
        var choice = AcoustIdSelection.Choose([Cluster(0.89, ("a", 5))]);

        Assert.Equal((IdentificationOutcome.NoMatch, null), (choice.Outcome, choice.RecordingId));
    }

    [Fact]
    public void ClustersWithNoRecordingAreNoMatch()
    {
        Assert.Equal(IdentificationOutcome.NoMatch, AcoustIdSelection.Choose([Cluster(0.99)]).Outcome);
        Assert.Equal(IdentificationOutcome.NoMatch, AcoustIdSelection.Choose([]).Outcome);
    }

    [Fact]
    public void NearTiedClustersOfOneRecordingAreOneAnswer()
    {
        var choice = AcoustIdSelection.Choose([Cluster(0.957, ("a", 5)), Cluster(0.939, ("a", 2), ("b", 1))]);

        Assert.Equal((IdentificationOutcome.Identified, "a"), (choice.Outcome, choice.RecordingId));
    }

    [Fact]
    public void NearTiedClustersOfDifferentRecordingsAreRefused()
    {
        var choice = AcoustIdSelection.Choose([Cluster(0.957, ("a", 5)), Cluster(0.939, ("b", 9))]);

        Assert.Equal((IdentificationOutcome.Ambiguous, null), (choice.Outcome, choice.RecordingId));
    }

    [Fact]
    public void AFarWeakerRivalDoesNotMatter()
    {
        var choice = AcoustIdSelection.Choose([Cluster(0.97, ("a", 5)), Cluster(0.91, ("b", 9))]);

        Assert.Equal("a", choice.RecordingId);
    }

    [Fact]
    public void ADominantRecordingIsTheMostSubmittedOne()
    {
        Assert.Equal("b", AcoustIdSelection.Choose([Cluster(0.95, ("a", 1), ("b", 8))]).RecordingId);
    }

    [Fact]
    public void FpcalcOutputIsRead() =>
        Assert.Equal(241, Fpcalc.Parse("""{"duration": 241.4, "fingerprint": "AQAA"}""")?.DurationSeconds);

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("""{"duration": 0.2, "fingerprint": "AQAA"}""")]
    [InlineData("""{"duration": 20, "fingerprint": ""}""")]
    public void NothingUsableIsNull(string said) => Assert.Null(Fpcalc.Parse(said));
}
