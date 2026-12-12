namespace Fonoteca.Library.Identify.Recognition;

internal enum IdentificationOutcome
{
    Identified,

    /// <summary>AcoustID has no cluster for the audio, or only a weak one.</summary>
    NoMatch,

    /// <summary>Two near-tied clusters name different recordings: a wrong answer is worse than none.</summary>
    Ambiguous,

    /// <summary>fpcalc could not read the file, which is about the file and not the music.</summary>
    Unfingerprintable,
}

/// <param name="Sources">How many submissions name this recording for the cluster; popularity, used only to say which one a cluster means.</param>
internal sealed record AcoustIdRecording(string Id, int Sources);

internal sealed record AcoustIdCluster(double Score, IReadOnlyList<AcoustIdRecording> Recordings);

internal sealed record AcoustIdChoice(IdentificationOutcome Outcome, string? RecordingId, double? Score);

/// <summary>
/// AcoustID answers in clusters and one recording routinely spans several, so a lossless rip and a
/// lossy one of the same song arrive as two near-tied clusters. They are the same answer when their
/// dominant recordings agree and a refusal when they do not.
/// </summary>
internal static class AcoustIdSelection
{
    public const double MinimumScore = 0.90;
    public const double MinimumMargin = 0.05;

    public static AcoustIdChoice Choose(IReadOnlyList<AcoustIdCluster> clusters)
    {
        var named = clusters.Where(cluster => cluster.Recordings.Count > 0).OrderByDescending(cluster => cluster.Score).ToList();
        if (named.Count == 0 || named[0].Score < MinimumScore)
        {
            return new AcoustIdChoice(IdentificationOutcome.NoMatch, null, named.Count == 0 ? null : named[0].Score);
        }

        var winner = named[0];
        var recording = Dominant(winner);
        var isContested = named.Skip(1)
            .Where(rival => winner.Score - rival.Score < MinimumMargin)
            .Any(rival => Dominant(rival) != recording);
        return isContested
            ? new AcoustIdChoice(IdentificationOutcome.Ambiguous, null, winner.Score)
            : new AcoustIdChoice(IdentificationOutcome.Identified, recording, winner.Score);
    }

    private static string Dominant(AcoustIdCluster cluster) =>
        cluster.Recordings.OrderByDescending(recording => recording.Sources).ThenBy(recording => recording.Id, StringComparer.Ordinal).First().Id;
}
