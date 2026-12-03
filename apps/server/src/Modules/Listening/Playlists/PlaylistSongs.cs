namespace Fonoteca.Listening.Playlists;

public static class PlaylistSongs
{
    /// <summary>
    /// The songs without those at <paramref name="positions"/>, which count only the songs
    /// <paramref name="isShown"/> accepts, from zero and as the list is before any is removed. A
    /// position naming no song is ignored.
    /// </summary>
    public static IEnumerable<string> WithoutShownPositions(
        IEnumerable<string> songIds,
        IReadOnlySet<int> positions,
        Func<string, bool> isShown)
    {
        var position = 0;
        foreach (var songId in songIds)
        {
            if (!isShown(songId) || !positions.Contains(position++))
            {
                yield return songId;
            }
        }
    }
}
