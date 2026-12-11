using System.Globalization;

namespace Fonoteca.Library.Quality.Integrity;

/// <summary>What a probe run found, in the sentence the activity log keeps.</summary>
internal static class ProbeSummary
{
    public static string Sentence(long files, long damaged)
    {
        var checkedFiles = files.ToString("N0", CultureInfo.InvariantCulture);
        return damaged == 0
            ? $"Checked {checkedFiles} files: none damaged"
            : $"Checked {checkedFiles} files: {damaged.ToString("N0", CultureInfo.InvariantCulture)} damaged";
    }
}
