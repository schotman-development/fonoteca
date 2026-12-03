using System.Globalization;
using Fonoteca.Library.Browsing;
using Fonoteca.Library.Lists;
using Fonoteca.Listening.Accounts;
using Fonoteca.Listening.Playlists;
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
            await Store(call).SaveAsync(owned with { SongIds = songIds }, call.CancellationToken).ConfigureAwait(false);

            // Read again for the time the store stamped.
            var saved = await FindOwnedAsync(call, playlistId).ConfigureAwait(false);
            return await WithSongsAsync(call, saved).ConfigureAwait(false);
        }

        var name = call.Parameters.Require("name");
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
        var isPublic = ReadPublic(parameters) ?? playlist.IsPublic;
        var positions = ReadPositionsToRemove(parameters);
        var added = parameters.FindAll("songIdToAdd");
        await EnsureHeldAsync(call, added).ConfigureAwait(false);

        var songIds = playlist.SongIds;
        if (positions.Count > 0)
        {
            var songs = await FindSongsAsync(call, songIds).ConfigureAwait(false);
            songIds = PlaylistSongs.WithoutShownPositions(songIds, positions, songs.ContainsKey).ToList();
        }

        var changed = playlist with
        {
            Name = parameters.Find("name") is { Length: > 0 } name ? name : playlist.Name,
            Comment = parameters.Find("comment") ?? playlist.Comment,
            IsPublic = isPublic,
            SongIds = [.. songIds, .. added],
        };
        await Store(call).SaveAsync(changed, call.CancellationToken).ConfigureAwait(false);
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

    private static bool? ReadPublic(SubsonicParameters parameters)
    {
        if (parameters.Find("public") is not { } text)
        {
            return null;
        }

        var isPublic = text.Equals("true", StringComparison.OrdinalIgnoreCase);
        return isPublic || text.Equals("false", StringComparison.OrdinalIgnoreCase)
            ? isPublic
            : throw new SubsonicException(SubsonicErrorCode.Generic, "Parameter is not true or false: public");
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
        return new("playlist", PlaylistMapping.ToPlaylistWithSongs(playlist, Shown(playlist, songs), call.Account));
    }

    /// <summary>The songs among these ids that the library holds, by id.</summary>
    private static async Task<Dictionary<string, Song>> FindSongsAsync(SubsonicCall call, IEnumerable<string> songIds)
    {
        var found = await call.Services.GetRequiredService<ILibraryLists>()
            .FindSongsAsync(songIds.Distinct().ToList(), null, call.CancellationToken)
            .ConfigureAwait(false);
        return found.ToDictionary(song => song.Id);
    }

    /// <summary>The playlist's songs in its order, without those the library no longer holds.</summary>
    private static List<Song> Shown(SavedPlaylist playlist, Dictionary<string, Song> songs) =>
        playlist.SongIds.Where(songs.ContainsKey).Select(id => songs[id]).ToList();

    private static IPlaylists Store(SubsonicCall call) => call.Services.GetRequiredService<IPlaylists>();
}
