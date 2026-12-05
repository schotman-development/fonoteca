using Fonoteca.Library.Index;

namespace Fonoteca.Library.Scan;

/// <summary>
/// The albums that are gone under one id and back under another: the same songs, where exactly one
/// album left and one arrived with them.
/// </summary>
internal static class AlbumMoves
{
    public static IReadOnlyList<(string From, string To)> Between(
        IReadOnlyList<SongRow> before,
        IReadOnlyList<SongRow> after)
    {
        var old = SongsByAlbum(before);
        var current = SongsByAlbum(after);
        var gone = old.Where(album => !current.ContainsKey(album.Key)).ToLookup(album => album.Value, album => album.Key);
        var arrived = current.Where(album => !old.ContainsKey(album.Key))
            .ToLookup(album => album.Value, album => album.Key);

        return gone
            .Where(songs => songs.Count() == 1 && arrived[songs.Key].Count() == 1)
            .Select(songs => (songs.Single(), arrived[songs.Key].Single()))
            .ToList();
    }

    /// <summary>Each album's songs, written so that equal sets compare equal.</summary>
    private static Dictionary<string, string> SongsByAlbum(IReadOnlyList<SongRow> songs) =>
        songs.Where(song => song.AlbumId is not null)
            .GroupBy(song => song.AlbumId!)
            .ToDictionary(
                album => album.Key,
                album => string.Join(' ', album.Select(song => song.SongId).Distinct().Order(StringComparer.Ordinal)));
}
