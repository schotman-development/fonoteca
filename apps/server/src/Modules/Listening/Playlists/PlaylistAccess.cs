namespace Fonoteca.Listening.Playlists;

public static class PlaylistAccess
{
    /// <summary>A playlist no account made (an empty owner) belongs to every account.</summary>
    public static bool IsOwnedBy(this SavedPlaylist playlist, string username) =>
        playlist.Owner.Length == 0 || string.Equals(playlist.Owner, username, StringComparison.Ordinal);

    public static bool IsVisibleTo(this SavedPlaylist playlist, string username) =>
        playlist.IsPublic || playlist.IsOwnedBy(username);
}
