using System.Globalization;
using Fonoteca.Library.Browsing;
using Fonoteca.OpenSubsonic.Annotation;
using Fonoteca.OpenSubsonic.Media;
using Fonoteca.OpenSubsonic.Protocol;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Fonoteca.OpenSubsonic.Browsing;

/// <summary>
/// The spec's Browsing category. <c>getIndexes</c> and <c>getMusicDirectory</c> show the folders on
/// disk, the others artists, albums and songs.
/// </summary>
public static class BrowsingEndpoints
{
    public static void MapBrowsingEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapSubsonic("getMusicFolders", GetMusicFoldersAsync);
        endpoints.MapSubsonic("getIndexes", GetIndexesAsync);
        endpoints.MapSubsonic("getMusicDirectory", GetMusicDirectoryAsync);
        endpoints.MapSubsonic("getArtists", GetArtistsAsync);
        endpoints.MapSubsonic("getArtist", GetArtistAsync);
        endpoints.MapSubsonic("getAlbum", GetAlbumAsync);
        endpoints.MapSubsonic("getSong", GetSongAsync);
        endpoints.MapSubsonic("getGenres", GetGenresAsync);
    }

    private static async Task<SubsonicPayload?> GetMusicFoldersAsync(SubsonicCall call)
    {
        var roots = await Folders(call).GetRootsAsync(call.CancellationToken).ConfigureAwait(false);
        var folders = roots.Where(root => call.Scope.Holds(root.Id)).Select(root => new MusicFolder { Id = root.Id, Name = root.Name }).ToList();
        return new("musicFolders", new MusicFolders { MusicFolder = folders });
    }

    private static async Task<SubsonicPayload?> GetIndexesAsync(SubsonicCall call)
    {
        var scope = await call.ReadScopeAsync().ConfigureAwait(false);
        var changed = await Folders(call).GetLastChangedAsync(call.CancellationToken).ConfigureAwait(false);
        var indexes = new Indexes
        {
            IgnoredArticles = NameIndex.IgnoredArticles,
            LastModified = changed.ToUnixTimeMilliseconds(),
        };

        if (IsUnchanged(call.Parameters, indexes.LastModified))
        {
            return new("indexes", indexes);
        }

        var contents = await Folders(call)
            .GetRootContentsAsync(scope, call.CancellationToken)
            .ConfigureAwait(false);
        var marks = await AccountMarks.ReadAsync(call).ConfigureAwait(false);
        await marks.IncludeAlbumFoldersAsync(call, contents.Folders.Select(folder => folder.Id))
            .ConfigureAwait(false);
        return new("indexes", indexes with
        {
            Index = NameIndex.Group(contents.Folders, folder => folder.Name)
                .Select(group => new FolderIndex
                {
                    Name = group.Key,
                    Artist = group.Select(folder => FolderMapping.ToArtist(folder, marks)).ToList(),
                })
                .ToList(),
            Child = contents.Songs.Select(song => SongMapping.ToChild(song, marks)).ToList(),
        });
    }

    private static async Task<SubsonicPayload?> GetMusicDirectoryAsync(SubsonicCall call)
    {
        var id = call.Parameters.Require("id");
        var listing = await Folders(call).FindFolderAsync(id, call.Scope, call.CancellationToken).ConfigureAwait(false)
            ?? throw SubsonicException.NotFound("Directory");
        var marks = await AccountMarks.ReadAsync(call).ConfigureAwait(false);
        await marks.IncludeAlbumFoldersAsync(
                call,
                listing.Contents.Folders.Select(folder => folder.Id).Prepend(listing.Folder.Id))
            .ConfigureAwait(false);
        return new("directory", FolderMapping.ToDirectory(listing, marks));
    }

    private static async Task<SubsonicPayload?> GetArtistsAsync(SubsonicCall call)
    {
        var scope = await call.ReadScopeAsync().ConfigureAwait(false);
        var artists = await Catalogue(call).GetArtistsAsync(scope, call.CancellationToken).ConfigureAwait(false);
        var marks = await AccountMarks.ReadAsync(call).ConfigureAwait(false);
        return new("artists", new ArtistsID3
        {
            IgnoredArticles = NameIndex.IgnoredArticles,
            Index = NameIndex.Group(artists, artist => artist.Name)
                .Select(group => new IndexID3
                {
                    Name = group.Key,
                    Artist = group.Select(artist => CatalogueMapping.ToArtist(artist, marks)).ToList(),
                })
                .ToList(),
        });
    }

    private static async Task<SubsonicPayload?> GetArtistAsync(SubsonicCall call)
    {
        var id = call.Parameters.Require("id");
        var artist = await Catalogue(call).FindArtistAsync(id, call.Scope, call.CancellationToken).ConfigureAwait(false)
            ?? throw SubsonicException.NotFound("Artist");
        var marks = await AccountMarks.ReadAsync(call).ConfigureAwait(false);
        return new("artist", CatalogueMapping.ToArtistWithAlbums(artist, marks));
    }

    private static async Task<SubsonicPayload?> GetAlbumAsync(SubsonicCall call)
    {
        var id = call.Parameters.Require("id");
        var album = await Catalogue(call).FindAlbumAsync(id, call.Scope, call.CancellationToken).ConfigureAwait(false)
            ?? throw SubsonicException.NotFound("Album");
        var marks = await AccountMarks.ReadAsync(call).ConfigureAwait(false);
        return new("album", CatalogueMapping.ToAlbumWithSongs(album, marks));
    }

    private static async Task<SubsonicPayload?> GetSongAsync(SubsonicCall call)
    {
        var id = call.Parameters.Require("id");
        var song = await Catalogue(call).FindSongAsync(id, call.Scope, call.CancellationToken).ConfigureAwait(false)
            ?? throw SubsonicException.NotFound("Song");
        var marks = await AccountMarks.ReadAsync(call).ConfigureAwait(false);
        return new("song", SongMapping.ToChild(song, marks));
    }

    private static async Task<SubsonicPayload?> GetGenresAsync(SubsonicCall call)
    {
        var genres = await Catalogue(call).GetGenresAsync(call.Scope, call.CancellationToken).ConfigureAwait(false);
        return new("genres", new Genres { Genre = genres.Select(CatalogueMapping.ToGenre).ToList() });
    }

    private static ILibraryFolders Folders(SubsonicCall call) => call.Services.GetRequiredService<ILibraryFolders>();

    private static ILibraryCatalogue Catalogue(SubsonicCall call) =>
        call.Services.GetRequiredService<ILibraryCatalogue>();

    // A value that is no number says nothing about what the client has, so it gets everything.
    private static bool IsUnchanged(SubsonicParameters parameters, long lastModified) =>
        long.TryParse(parameters.Find("ifModifiedSince"), CultureInfo.InvariantCulture, out var since)
        && lastModified <= since;
}
