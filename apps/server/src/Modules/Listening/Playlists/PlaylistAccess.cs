namespace Fonoteca.Listening.Playlists;

public static class PlaylistAccess
{
    public static bool IsOwnedBy(this SavedPlaylist playlist, string username) =>
        string.Equals(playlist.Owner, username, StringComparison.Ordinal);

    public static bool IsVisibleTo(this SavedPlaylist playlist, string username) =>
        playlist.IsPublic || playlist.IsOwnedBy(username);
}
