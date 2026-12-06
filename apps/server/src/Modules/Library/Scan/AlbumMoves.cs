using Fonoteca.Library.Index;

namespace Fonoteca.Library.Scan;

/// <summary>
/// The albums that are gone under one id and whose songs all sit together in one album now, a new
/// one or one that took them in. Twins, albums of the same songs, are never carried: nothing says
/// which one is which.
/// </summary>
internal static class AlbumMoves
{
    public static IReadOnlyList<(string From, string To)> Between(
        IReadOnlyList<SongRow> before,
        IReadOnlyList<SongRow> after)
    {
        var old = SongsByAlbum(before);
        var current = SongsByAlbum(after);
        var gone = old.Where(album => !current.ContainsKey(album.Key)).ToList();
        var twins = gone.GroupBy(album => album.Value).Where(group => group.Count() > 1).Select(group => group.Key).ToHashSet();

        return gone
            .Where(album => !twins.Contains(album.Value))
            .Select(album => (From: album.Key, Holders: current.Where(each => album.Value.IsSubsetOf(each.Value)).ToList()))
            .Where(move => move.Holders.Count == 1)
            .Select(move => (move.From, move.Holders.Single().Key))
            .ToList();
    }

    private static Dictionary<string, HashSet<string>> SongsByAlbum(IReadOnlyList<SongRow> songs) =>
        songs.Where(song => song.AlbumId is not null)
            .GroupBy(song => song.AlbumId!)
            .ToDictionary(album => album.Key, album => album.Select(song => song.SongId).ToHashSet());
}
