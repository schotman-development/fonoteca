using Fonoteca.Library.Browsing;
using Fonoteca.Library.Lists;
using Fonoteca.Listening.Hearts;
using Fonoteca.Listening.Plays;
using Fonoteca.OpenSubsonic.Annotation;
using Fonoteca.OpenSubsonic.Browsing;
using Fonoteca.OpenSubsonic.Media;
using Fonoteca.OpenSubsonic.Protocol;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Fonoteca.OpenSubsonic.Lists;

/// <summary>
/// The spec's Lists category. <c>getAlbumList</c> and <c>getStarred</c> belong to the folder views,
/// their <c>2</c> twins to artists and albums.
/// </summary>
public static class ListEndpoints
{
    private const int DefaultSize = 10;
    private const int MaximumSize = 500;

    public static void MapListEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapSubsonic("getAlbumList", GetAlbumListAsync);
        endpoints.MapSubsonic("getAlbumList2", GetAlbumList2Async);
        endpoints.MapSubsonic("getRandomSongs", GetRandomSongsAsync);
        endpoints.MapSubsonic("getSongsByGenre", GetSongsByGenreAsync);
        endpoints.MapSubsonic("getNowPlaying", GetNowPlayingAsync);
        endpoints.MapSubsonic("getStarred", GetStarredAsync);
        endpoints.MapSubsonic("getStarred2", GetStarred2Async);
    }

    private static async Task<SubsonicPayload?> GetAlbumListAsync(SubsonicCall call)
    {
        var albums = await ListAlbumsAsync(call, forFolderViews: true).ConfigureAwait(false);
        var marks = await AccountMarks.ReadAsync(call).ConfigureAwait(false);
        return new("albumList", new AlbumList { Album = AlbumEntryMapping.ToFolderEntries(albums, marks).ToList() });
    }

    private static async Task<SubsonicPayload?> GetAlbumList2Async(SubsonicCall call)
    {
        var albums = await ListAlbumsAsync(call, forFolderViews: false).ConfigureAwait(false);
        var marks = await AccountMarks.ReadAsync(call).ConfigureAwait(false);
        return new("albumList2", new AlbumList2
        {
            Album = albums.Select(album => CatalogueMapping.ToAlbum(album, marks)).ToList(),
        });
    }

    private static async Task<SubsonicPayload?> GetRandomSongsAsync(SubsonicCall call)
    {
        var size = call.Parameters.FindCount("size", DefaultSize, MaximumSize);
        var query = new RandomSongQuery(size, await call.ReadScopeAsync().ConfigureAwait(false))
        {
            Genre = call.Parameters.Find("genre") is { Length: > 0 } genre ? genre : null,
            FromYear = call.Parameters.FindNumber("fromYear"),
            ToYear = call.Parameters.FindNumber("toYear"),
        };
        var songs = await Library(call).GetRandomSongsAsync(query, call.CancellationToken).ConfigureAwait(false);
        return new("randomSongs", await ToSongsAsync(call, songs).ConfigureAwait(false));
    }

    private static async Task<SubsonicPayload?> GetSongsByGenreAsync(SubsonicCall call)
    {
        var query = new GenreSongQuery(
            call.Parameters.Require("genre"),
            call.Parameters.FindOffset("offset"),
            call.Parameters.FindCount("count", DefaultSize, MaximumSize),
            await call.ReadScopeAsync().ConfigureAwait(false));
        var songs = await Library(call).GetSongsByGenreAsync(query, call.CancellationToken).ConfigureAwait(false);
        return new("songsByGenre", await ToSongsAsync(call, songs).ConfigureAwait(false));
    }

    private static async Task<SubsonicPayload?> GetNowPlayingAsync(SubsonicCall call)
    {
        var playing = await History(call).GetPlayingNowAsync(call.CancellationToken).ConfigureAwait(false);
        var found = await Library(call)
            .FindSongsAsync(playing.Select(play => play.SongId).Distinct().ToList(), call.Scope, call.CancellationToken)
            .ConfigureAwait(false);
        var songs = found.ToDictionary(song => song.Id);
        var now = call.Services.GetRequiredService<TimeProvider>().GetUtcNow();
        var marks = await AccountMarks.ReadAsync(call).ConfigureAwait(false);

        var entries = playing
            .Where(play => songs.ContainsKey(play.SongId))
            .Select(play => new NowPlayingEntry(
                SongMapping.ToChild(songs[play.SongId], marks),
                play.Username,
                Math.Max(0, (int)(now - play.Since).TotalMinutes),
                play.PlayerId)
            {
                PlayerName = play.PlayerName,
                State = play.Timeline is { } timeline ? PlaybackParameters.NameOf(timeline.State) : null,
                PositionMs = (long?)play.Timeline?.Position.TotalMilliseconds,
                PlaybackRate = play.Timeline?.Rate,
            })
            .ToList();
        return new("nowPlaying", new NowPlaying { Entry = entries });
    }

    private static async Task<SubsonicPayload?> GetStarredAsync(SubsonicCall call)
    {
        var scope = await call.ReadScopeAsync().ConfigureAwait(false);
        var ids = await HeartedIdsAsync(call).ConfigureAwait(false);
        var folders = await Library(call).FindFoldersAsync(ids, scope, call.CancellationToken).ConfigureAwait(false);
        var albums = await FindAlbumsAsync(call, ids, scope, forFolderViews: true).ConfigureAwait(false);
        var songs = await Library(call).FindSongsAsync(ids, scope, call.CancellationToken).ConfigureAwait(false);
        var marks = await AccountMarks.ReadAsync(call).ConfigureAwait(false);

        return new("starred", new Starred
        {
            Artist = folders.Where(found => !found.IsAlbum)
                .Select(found => FolderMapping.ToArtist(found.Folder, marks))
                .ToList(),

            // Hearted as an album or by its folder: the entry carries the folder's id either way.
            Album = AlbumEntryMapping.ToFolderEntries(albums, marks).ToList(),
            Song = songs.Select(song => SongMapping.ToChild(song, marks)).ToList(),
        });
    }

    private static async Task<SubsonicPayload?> GetStarred2Async(SubsonicCall call)
    {
        var scope = await call.ReadScopeAsync().ConfigureAwait(false);
        var ids = await HeartedIdsAsync(call).ConfigureAwait(false);
        var artists = await Library(call).FindArtistsAsync(ids, scope, call.CancellationToken).ConfigureAwait(false);
        var albums = await FindAlbumsAsync(call, ids, scope, forFolderViews: false).ConfigureAwait(false);
        var songs = await Library(call).FindSongsAsync(ids, scope, call.CancellationToken).ConfigureAwait(false);
        var marks = await AccountMarks.ReadAsync(call).ConfigureAwait(false);

        return new("starred2", new Starred2
        {
            Artist = artists.Select(artist => CatalogueMapping.ToArtist(artist, marks)).ToList(),
            Album = albums.Select(album => CatalogueMapping.ToAlbum(album, marks)).ToList(),
            Song = songs.Select(song => SongMapping.ToChild(song, marks)).ToList(),
        });
    }

    private static async Task<IReadOnlyList<AlbumSummary>> ListAlbumsAsync(SubsonicCall call, bool forFolderViews)
    {
        var selection = await ReadSelectionAsync(call).ConfigureAwait(false);
        var query = new AlbumQuery(selection, await call.ReadScopeAsync().ConfigureAwait(false))
        {
            ForFolderViews = forFolderViews,
            Offset = call.Parameters.FindOffset("offset"),
            Count = call.Parameters.FindCount("size", DefaultSize, MaximumSize),
        };
        return await Library(call).GetAlbumsAsync(query, call.CancellationToken).ConfigureAwait(false);
    }

    private static async Task<AlbumSelection> ReadSelectionAsync(SubsonicCall call)
    {
        var parameters = call.Parameters;
        var type = parameters.Require("type");
        return type switch
        {
            "random" => new AlbumSelection.AtRandom(),
            "newest" => new AlbumSelection.NewestFirst(),
            "alphabeticalByName" => new AlbumSelection.ByName(),
            "alphabeticalByArtist" => new AlbumSelection.ByArtist(),
            "byYear" => new AlbumSelection.InYears(
                parameters.RequireNumber("fromYear"),
                parameters.RequireNumber("toYear")),
            "byGenre" => new AlbumSelection.InGenre(parameters.Require("genre")),
            "starred" => new AlbumSelection.Among(await HeartedIdsAsync(call).ConfigureAwait(false)),
            "highest" => new AlbumSelection.Among(await call.Services.GetRequiredService<IRatings>()
                .GetHighestRatedAsync(call.Account, call.CancellationToken)
                .ConfigureAwait(false)),
            "frequent" => new AlbumSelection.Among(await History(call)
                .GetMostPlayedAlbumsAsync(call.Account, call.CancellationToken)
                .ConfigureAwait(false)),
            "recent" => new AlbumSelection.Among(await History(call)
                .GetRecentlyPlayedAlbumsAsync(call.Account, call.CancellationToken)
                .ConfigureAwait(false)),
            _ => throw new SubsonicException(SubsonicErrorCode.Generic, $"Unknown list type: {type}"),
        };
    }

    private static Task<IReadOnlyList<AlbumSummary>> FindAlbumsAsync(
        SubsonicCall call,
        IReadOnlyList<string> ids,
        MusicScope scope,
        bool forFolderViews) =>
        Library(call).GetAlbumsAsync(
            new AlbumQuery(new AlbumSelection.Among(ids), scope) { ForFolderViews = forFolderViews },
            call.CancellationToken);

    private static async Task<Songs> ToSongsAsync(SubsonicCall call, IReadOnlyList<Song> songs)
    {
        var marks = await AccountMarks.ReadAsync(call).ConfigureAwait(false);
        return new Songs { Song = songs.Select(song => SongMapping.ToChild(song, marks)).ToList() };
    }

    private static async Task<IReadOnlyList<string>> HeartedIdsAsync(SubsonicCall call)
    {
        var hearts = await call.Services.GetRequiredService<IHearts>()
            .GetHeartedAsync(call.Account, call.CancellationToken)
            .ConfigureAwait(false);
        return hearts.Select(heart => heart.Id).ToList();
    }

    private static ILibraryLists Library(SubsonicCall call) => call.Services.GetRequiredService<ILibraryLists>();

    private static IPlayHistory History(SubsonicCall call) => call.Services.GetRequiredService<IPlayHistory>();
}
