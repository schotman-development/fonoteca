using System.Globalization;
using Fonoteca.Library.Browsing;
using Fonoteca.Library.Lists;
using Fonoteca.Listening.Accounts;
using Fonoteca.Listening.Playlists;
using Fonoteca.OpenSubsonic.Annotation;
using Fonoteca.OpenSubsonic.Media;
using Fonoteca.OpenSubsonic.Protocol;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Fonoteca.OpenSubsonic.Playlists;

/// <summary>
/// The spec's Playlists category. A playlist the caller may not see is answered as one that does
/// not exist. Everything a change asks for is checked before any of it is saved.
/// </summary>
public static class PlaylistEndpoints
{
    public static void MapPlaylistEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapSubsonic("getPlaylists", GetPlaylistsAsync);
        endpoints.MapSubsonic("getPlaylist", GetPlaylistAsync);
        endpoints.MapSubsonic("createPlaylist", CreatePlaylistAsync);
        endpoints.MapSubsonic("updatePlaylist", UpdatePlaylistAsync);
        endpoints.MapSubsonic("deletePlaylist", DeletePlaylistAsync);
    }

    private static async Task<SubsonicPayload?> GetPlaylistsAsync(SubsonicCall call)
    {
        var username = ReadListedUsername(call);
        var all = await Store(call).GetAllAsync(call.CancellationToken).ConfigureAwait(false);
        var visible = all.Where(playlist => playlist.IsVisibleTo(username)).ToList();
        var songs = await FindSongsAsync(call, visible.SelectMany(playlist => playlist.SongIds))
            .ConfigureAwait(false);

        return new("playlists", new PlaylistList
        {
            Playlist = visible
                .Select(playlist => PlaylistMapping.ToPlaylist(playlist, Shown(playlist, songs), call.Account))
                .ToList(),
        });
    }

    private static async Task<SubsonicPayload?> GetPlaylistAsync(SubsonicCall call)
    {
        var playlist = await FindVisibleAsync(call, call.Parameters.Require("id")).ConfigureAwait(false);
        return await WithSongsAsync(call, playlist).ConfigureAwait(false);
    }

    private static async Task<SubsonicPayload?> CreatePlaylistAsync(SubsonicCall call)
    {
        var songIds = call.Parameters.FindAll("songId");
        if (call.Parameters.Find("playlistId") is { Length: > 0 } playlistId)
        {
            var owned = await FindOwnedAsync(call, playlistId).ConfigureAwait(false);
            await EnsureHeldAsync(call, songIds).ConfigureAwait(false);
            var saved = await ChangeAsync(call, owned.Id, async current =>
            {
                // What the caller cannot see was not theirs to replace, as with updatePlaylist's removals.
                var shown = await FindSongsAsync(call, current.SongIds).ConfigureAwait(false);
                var unseen = current.SongIds.Where(songId => !shown.ContainsKey(songId));
                return current with { SongIds = [.. songIds, .. unseen] };
            }).ConfigureAwait(false);
            return await WithSongsAsync(call, saved).ConfigureAwait(false);
        }

        var name = call.Parameters.RequireText("name");
        await EnsureHeldAsync(call, songIds).ConfigureAwait(false);
        var created = await Store(call)
            .AddAsync(call.Account.Username, name, songIds, call.CancellationToken)
            .ConfigureAwait(false);
        return await WithSongsAsync(call, created).ConfigureAwait(false);
    }

    private static async Task<SubsonicPayload?> UpdatePlaylistAsync(SubsonicCall call)
    {
        var parameters = call.Parameters;
        var playlist = await FindOwnedAsync(call, parameters.Require("playlistId")).ConfigureAwait(false);
        var isPublic = parameters.FindFlag("public");
        var positions = ReadPositionsToRemove(parameters);
        var added = parameters.FindAll("songIdToAdd");
        await EnsureHeldAsync(call, added).ConfigureAwait(false);

        var name = parameters.FindText("name") is { Length: > 0 } given ? given : null;
        await ChangeAsync(call, playlist.Id, async current =>
        {
            var songIds = current.SongIds;
            if (positions.Count > 0)
            {
                var songs = await FindSongsAsync(call, songIds).ConfigureAwait(false);
                songIds = PlaylistSongs.WithoutShownPositions(songIds, positions, songs.ContainsKey).ToList();
            }

            return current with
            {
                Name = name ?? current.Name,
                Comment = parameters.FindText("comment") ?? current.Comment,
                IsPublic = isPublic ?? current.IsPublic,
                SongIds = [.. songIds, .. added],
            };
        }).ConfigureAwait(false);
        return null;
    }

    private static async Task<SubsonicPayload?> DeletePlaylistAsync(SubsonicCall call)
    {
        var playlist = await FindOwnedAsync(call, call.Parameters.Require("id")).ConfigureAwait(false);
        await Store(call).DeleteAsync(playlist.Id, call.CancellationToken).ConfigureAwait(false);
        return null;
    }

    // Only an admin may ask for what somebody else sees.
    private static string ReadListedUsername(SubsonicCall call)
    {
        var own = call.Account.Username;
        if (call.Parameters.Find("username") is not { Length: > 0 } username || username == own)
        {
            return own;
        }

        return call.Account.IsAdmin ? username : throw SubsonicException.NotAuthorized();
    }

    private static async Task<SavedPlaylist> FindVisibleAsync(SubsonicCall call, string playlistId) =>
        await Store(call).FindAsync(playlistId, call.CancellationToken).ConfigureAwait(false) is { } playlist
        && playlist.IsVisibleTo(call.Account.Username)
            ? playlist
            : throw SubsonicException.NotFound("Playlist");

    private static async Task<SavedPlaylist> FindOwnedAsync(SubsonicCall call, string playlistId)
    {
        var playlist = await FindVisibleAsync(call, playlistId).ConfigureAwait(false);
        return playlist.IsOwnedBy(call.Account.Username) ? playlist : throw SubsonicException.NotAuthorized();
    }

    private static HashSet<int> ReadPositionsToRemove(SubsonicParameters parameters) =>
        parameters.FindAll("songIndexToRemove")
            .Select(text => int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var at)
                ? at
                : throw new SubsonicException(SubsonicErrorCode.Generic, "Parameter is not a number: songIndexToRemove"))
            .ToHashSet();

    private static async Task EnsureHeldAsync(SubsonicCall call, IReadOnlyList<string> songIds)
    {
        var songs = await FindSongsAsync(call, songIds).ConfigureAwait(false);
        if (!songIds.All(songs.ContainsKey))
        {
            throw SubsonicException.NotFound("Song");
        }
    }

    private static async Task<SubsonicPayload> WithSongsAsync(SubsonicCall call, SavedPlaylist playlist)
    {
        var songs = await FindSongsAsync(call, playlist.SongIds).ConfigureAwait(false);
        var marks = await AccountMarks.ReadAsync(call).ConfigureAwait(false);
        return new(
            "playlist",
            PlaylistMapping.ToPlaylistWithSongs(playlist, Shown(playlist, songs), call.Account, marks));
    }

    /// <summary>The songs among these ids that the library holds, by id.</summary>
    private static async Task<Dictionary<string, Song>> FindSongsAsync(SubsonicCall call, IEnumerable<string> songIds)
    {
        var found = await call.Services.GetRequiredService<ILibraryLists>()
            .FindSongsAsync(songIds.Distinct().ToList(), call.Scope, call.CancellationToken)
            .ConfigureAwait(false);
        return found.ToDictionary(song => song.Id);
    }

    /// <summary>The playlist's songs in its order, without those the library no longer holds.</summary>
    private static List<Song> Shown(SavedPlaylist playlist, Dictionary<string, Song> songs) =>
        playlist.SongIds.Where(songs.ContainsKey).Select(id => songs[id]).ToList();

    /// <summary>Changes the playlist as it is when its turn comes; one deleted meanwhile is not found.</summary>
    private static async Task<SavedPlaylist> ChangeAsync(
        SubsonicCall call,
        string playlistId,
        Func<SavedPlaylist, Task<SavedPlaylist>> change) =>
        await Store(call).ChangeAsync(playlistId, change, call.CancellationToken).ConfigureAwait(false)
        ?? throw SubsonicException.NotFound("Playlist");

    private static IPlaylists Store(SubsonicCall call) => call.Services.GetRequiredService<IPlaylists>();
}
