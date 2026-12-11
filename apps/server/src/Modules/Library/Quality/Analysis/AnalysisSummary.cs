using System.Globalization;

namespace Fonoteca.Library.Quality.Analysis;

/// <summary>What an analyse run found, in the sentence the activity log keeps.</summary>
internal static class AnalysisSummary
{
    public static string Sentence(long files, long clipped)
    {
        var analysed = files.ToString("N0", CultureInfo.InvariantCulture);
        return clipped == 0
            ? $"Analysed {analysed} files: none clipped"
            : $"Analysed {analysed} files: {clipped.ToString("N0", CultureInfo.InvariantCulture)} clipped";
    }
}
