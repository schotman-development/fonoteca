using Fonoteca.Library.Browsing;
using Fonoteca.Library.Lists;
using Fonoteca.Listening.Hearts;
using Fonoteca.Listening.Plays;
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
        return new("albumList", new AlbumList { Album = ToFolderEntries(albums).ToList() });
    }

    private static async Task<SubsonicPayload?> GetAlbumList2Async(SubsonicCall call)
    {
        var albums = await ListAlbumsAsync(call, forFolderViews: false).ConfigureAwait(false);
        return new("albumList2", new AlbumList2 { Album = albums.Select(CatalogueMapping.ToAlbum).ToList() });
    }

    private static async Task<SubsonicPayload?> GetRandomSongsAsync(SubsonicCall call)
    {
        var query = new RandomSongQuery(ReadSize(call.Parameters, "size"))
        {
            Genre = call.Parameters.Find("genre") is { Length: > 0 } genre ? genre : null,
            FromYear = call.Parameters.FindNumber("fromYear"),
            ToYear = call.Parameters.FindNumber("toYear"),
            RootId = await call.ReadRootIdAsync().ConfigureAwait(false),
        };
        var songs = await Library(call).GetRandomSongsAsync(query, call.CancellationToken).ConfigureAwait(false);
        return new("randomSongs", ToSongs(songs));
    }

    private static async Task<SubsonicPayload?> GetSongsByGenreAsync(SubsonicCall call)
    {
        var query = new GenreSongQuery(
            call.Parameters.Require("genre"),
            ReadOffset(call.Parameters),
            ReadSize(call.Parameters, "count"))
        {
            RootId = await call.ReadRootIdAsync().ConfigureAwait(false),
        };
        var songs = await Library(call).GetSongsByGenreAsync(query, call.CancellationToken).ConfigureAwait(false);
        return new("songsByGenre", ToSongs(songs));
    }

    private static async Task<SubsonicPayload?> GetNowPlayingAsync(SubsonicCall call)
    {
        var playing = await History(call).GetPlayingNowAsync(call.CancellationToken).ConfigureAwait(false);
        var found = await Library(call)
            .FindSongsAsync(playing.Select(play => play.SongId).Distinct().ToList(), null, call.CancellationToken)
            .ConfigureAwait(false);
        var songs = found.ToDictionary(song => song.Id);
        var now = call.Services.GetRequiredService<TimeProvider>().GetUtcNow();

        var entries = playing
            .Where(play => songs.ContainsKey(play.SongId))
            .Select(play => new NowPlayingEntry(
                SongMapping.ToChild(songs[play.SongId]),
                play.Username,
                Math.Max(0, (int)(now - play.Since).TotalMinutes),
                play.PlayerId)
            {
                PlayerName = play.PlayerName,
            })
            .ToList();
        return new("nowPlaying", new NowPlaying { Entry = entries });
    }

    private static async Task<SubsonicPayload?> GetStarredAsync(SubsonicCall call)
    {
        var rootId = await call.ReadRootIdAsync().ConfigureAwait(false);
        var hearts = await HeartsAsync(call).ConfigureAwait(false);
        var ids = hearts.Select(heart => heart.Id).ToList();
        var folders = await Library(call).FindFoldersAsync(ids, rootId, call.CancellationToken).ConfigureAwait(false);
        var albums = await FindAlbumsAsync(call, ids, rootId, forFolderViews: true).ConfigureAwait(false);
        var songs = await Library(call).FindSongsAsync(ids, rootId, call.CancellationToken).ConfigureAwait(false);
        var heartedAt = hearts.ToDictionary(heart => heart.Id, heart => heart.At);

        return new("starred", new Starred
        {
            Artist = folders.Where(found => !found.IsAlbum)
                .Select(found => FolderMapping.ToArtist(found.Folder) with { Starred = heartedAt[found.Folder.Id] })
                .ToList(),

            // Hearted as an album or by its folder: the entry carries the folder's id either way.
            Album = albums.Where(album => album.Folder is not null)
                .Select(album => AlbumEntryMapping.ToChild(album, album.Folder!) with
                {
                    Starred = heartedAt.TryGetValue(album.Id, out var at) ? at : heartedAt[album.Folder!.Id],
                })
                .ToList(),
            Song = songs.Select(song => SongMapping.ToChild(song) with { Starred = heartedAt[song.Id] }).ToList(),
        });
    }

    private static async Task<SubsonicPayload?> GetStarred2Async(SubsonicCall call)
    {
        var rootId = await call.ReadRootIdAsync().ConfigureAwait(false);
        var hearts = await HeartsAsync(call).ConfigureAwait(false);
        var ids = hearts.Select(heart => heart.Id).ToList();
        var artists = await Library(call).FindArtistsAsync(ids, rootId, call.CancellationToken).ConfigureAwait(false);
        var albums = await FindAlbumsAsync(call, ids, rootId, forFolderViews: false).ConfigureAwait(false);
        var songs = await Library(call).FindSongsAsync(ids, rootId, call.CancellationToken).ConfigureAwait(false);
        var heartedAt = hearts.ToDictionary(heart => heart.Id, heart => heart.At);

        return new("starred2", new Starred2
        {
            Artist = artists.Select(artist => CatalogueMapping.ToArtist(artist) with { Starred = heartedAt[artist.Id] })
                .ToList(),
            Album = albums.Select(album => CatalogueMapping.ToAlbum(album) with { Starred = heartedAt[album.Id] })
                .ToList(),
            Song = songs.Select(song => SongMapping.ToChild(song) with { Starred = heartedAt[song.Id] }).ToList(),
        });
    }

    private static async Task<IReadOnlyList<AlbumSummary>> ListAlbumsAsync(SubsonicCall call, bool forFolderViews)
    {
        var selection = await ReadSelectionAsync(call).ConfigureAwait(false);
        var query = new AlbumQuery(selection)
        {
            ForFolderViews = forFolderViews,
            Offset = ReadOffset(call.Parameters),
            Count = ReadSize(call.Parameters, "size"),
            RootId = await call.ReadRootIdAsync().ConfigureAwait(false),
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
            "starred" => new AlbumSelection.Among(
                (await HeartsAsync(call).ConfigureAwait(false)).Select(heart => heart.Id).ToList()),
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
        int? rootId,
        bool forFolderViews) =>
        Library(call).GetAlbumsAsync(
            new AlbumQuery(new AlbumSelection.Among(ids)) { RootId = rootId, ForFolderViews = forFolderViews },
            call.CancellationToken);

    private static IEnumerable<Child> ToFolderEntries(IEnumerable<AlbumSummary> albums) =>
        albums.Where(album => album.Folder is not null)
            .Select(album => AlbumEntryMapping.ToChild(album, album.Folder!));

    private static Songs ToSongs(IReadOnlyList<Song> songs) => new() { Song = songs.Select(SongMapping.ToChild).ToList() };

    private static int ReadSize(SubsonicParameters parameters, string name) =>
        Math.Clamp(parameters.FindNumber(name) ?? DefaultSize, 0, MaximumSize);

    private static int ReadOffset(SubsonicParameters parameters) => Math.Max(0, parameters.FindNumber("offset") ?? 0);

    private static Task<IReadOnlyList<Heart>> HeartsAsync(SubsonicCall call) =>
        call.Services.GetRequiredService<IHearts>().GetHeartedAsync(call.Account, call.CancellationToken);

    private static ILibraryLists Library(SubsonicCall call) => call.Services.GetRequiredService<ILibraryLists>();

    private static IPlayHistory History(SubsonicCall call) => call.Services.GetRequiredService<IPlayHistory>();
}
