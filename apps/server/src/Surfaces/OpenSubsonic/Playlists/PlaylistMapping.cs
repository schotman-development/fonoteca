using Fonoteca.Library.Browsing;
using Fonoteca.Listening.Accounts;
using Fonoteca.Listening.Playlists;
using Fonoteca.OpenSubsonic.Annotation;
using Fonoteca.OpenSubsonic.Media;

namespace Fonoteca.OpenSubsonic.Playlists;

internal static class PlaylistMapping
{
    /// <summary>A playlist as the caller sees it, counted over the songs shown.</summary>
    public static Playlist ToPlaylist(SavedPlaylist playlist, IReadOnlyList<Song> shown, Account caller) => new()
    {
        Id = playlist.Id,
        Name = playlist.Name,
        Comment = playlist.Comment,
        Owner = playlist.Owner.Length == 0 ? null : playlist.Owner,
        Public = playlist.IsPublic,
        Readonly = !playlist.IsOwnedBy(caller.Username),
        SongCount = shown.Count,
        Duration = SongMapping.Seconds(
            shown.Aggregate(TimeSpan.Zero, (total, song) => total + (song.Duration ?? TimeSpan.Zero))),
        Created = playlist.Created,
        Changed = playlist.Changed,
    };

    public static PlaylistWithSongs ToPlaylistWithSongs(
        SavedPlaylist playlist,
        IReadOnlyList<Song> shown,
        Account caller,
        AccountMarks marks) =>
        new(ToPlaylist(playlist, shown, caller))
        {
            Entry = shown.Select(song => SongMapping.ToChild(song, marks)).ToList(),
        };
}
