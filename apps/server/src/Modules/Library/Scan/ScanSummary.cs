using System.Globalization;

namespace Fonoteca.Library.Scan;

/// <summary>What a scan found, in the sentence the activity log keeps.</summary>
internal static class ScanSummary
{
    public static string Sentence(int files, int added, int removed)
    {
        var total = files.ToString("N0", CultureInfo.InvariantCulture);
        if (added == 0 && removed == 0)
        {
            return $"Scanned the library: {total} files, nothing changed";
        }

        var changes = new List<string>();
        if (added > 0)
        {
            changes.Add($"{added.ToString("N0", CultureInfo.InvariantCulture)} new");
        }

        if (removed > 0)
        {
            changes.Add($"{removed.ToString("N0", CultureInfo.InvariantCulture)} gone");
        }

        return $"Scanned the library: {total} files, {string.Join(", ", changes)}";
    }
}
