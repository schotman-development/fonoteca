namespace Fonoteca.Library.Quality.Integrity;

internal static class IntegrityRule
{
    private const int LongestMessage = 500;

    /// <summary>
    /// What is wrong with a file, from how its decode ended; null where nothing is. The decoder
    /// speaks only at <c>-v error</c>, so anything it says while exiting zero is still it objecting.
    /// </summary>
    public static string? Damage(int exitCode, string errors)
    {
        var said = errors.Trim();
        if (said.Length > 0)
        {
            return said.Length > LongestMessage ? said[..LongestMessage] : said;
        }

        return exitCode == 0 ? null : $"The decoder stopped with exit code {exitCode}.";
    }

    /// <summary>A check answers for the file as it was then; a file that has since changed is asked again.</summary>
    public static bool IsStale(Index.IntegrityRow? checkedBefore, long size, DateTimeOffset modified) =>
        checkedBefore is null || checkedBefore.Size != size || checkedBefore.Modified != modified;
}
