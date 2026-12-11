using Fonoteca.Listening.Playlists;

namespace Fonoteca.Listening.Tests;

public sealed class PlaylistAccessTests
{
    private static SavedPlaylist Playlist(string owner, bool isPublic) => new()
    {
        Id = "pl-x",
        Name = "x",
        Owner = owner,
        SongIds = [],
        Created = DateTimeOffset.UnixEpoch,
        Changed = DateTimeOffset.UnixEpoch,
        IsPublic = isPublic,
    };

    [Fact]
    public void APrivatePlaylistIsItsOwnersAlone()
    {
        var playlist = Playlist("ann", isPublic: false);

        Assert.True(playlist.IsOwnedBy("ann") && playlist.IsVisibleTo("ann"));
        Assert.False(playlist.IsOwnedBy("bo") || playlist.IsVisibleTo("bo"));
    }

    [Fact]
    public void APublicPlaylistIsSeenByAllAndChangedByItsOwner()
    {
        var playlist = Playlist("ann", isPublic: true);

        Assert.True(playlist.IsVisibleTo("bo"));
        Assert.False(playlist.IsOwnedBy("bo"));
    }

    [Fact]
    public void APlaylistNoAccountMadeBelongsToEverybody()
    {
        var playlist = Playlist("", isPublic: false);

        Assert.True(playlist.IsOwnedBy("ann") && playlist.IsOwnedBy("bo") && playlist.IsVisibleTo("bo"));
    }
}
