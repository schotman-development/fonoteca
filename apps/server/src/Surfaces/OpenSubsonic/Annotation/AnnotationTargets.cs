using Fonoteca.Library.Browsing;
using Fonoteca.Library.Lists;
using Fonoteca.OpenSubsonic.Protocol;
using Microsoft.Extensions.DependencyInjection;

namespace Fonoteca.OpenSubsonic.Annotation;

/// <summary>
/// What a heart or rating is about. <c>id</c> names a song, album, artist or folder, and an album's
/// folder stands for the album, so that one mark shows in both views.
/// </summary>
internal static class AnnotationTargets
{
    /// <summary>The ids to mark. Refuses the request where the library does not hold one.</summary>
    public static async Task<IReadOnlyList<string>> HeldAsync(
        SubsonicCall call,
        IReadOnlyList<string> ids,
        IReadOnlyList<string> albumIds,
        IReadOnlyList<string> artistIds)
    {
        var targets = await ResolveIdsAsync(call, ids, call.Scope).ConfigureAwait(false);
        if (!ids.All(targets.Contains))
        {
            throw SubsonicException.NotFound("Item");
        }

        var albums = await FindAlbumsAsync(call, albumIds, call.Scope, forFolderViews: false).ConfigureAwait(false);
        var heldAlbums = albums.Select(album => album.Id).ToHashSet();
        if (!albumIds.All(heldAlbums.Contains))
        {
            throw SubsonicException.NotFound("Album");
        }

        var artists = await Library(call).FindArtistsAsync(artistIds, call.Scope, call.CancellationToken)
            .ConfigureAwait(false);
        var heldArtists = artists.Select(artist => artist.Id).ToHashSet();
        if (!artistIds.All(heldArtists.Contains))
        {
            throw SubsonicException.NotFound("Artist");
        }

        return ids.SelectMany(id => targets[id]).Concat(albumIds).Concat(artistIds).Distinct().ToList();
    }

    /// <summary>
    /// The ids to unmark: those given, held or not, so that a mark on what the library lost can
    /// still be removed, the albums whose folders are among them, and the folders of the albums, as
    /// a mark may be older than the folder's becoming the album's. Looked up everywhere: a mark is
    /// the caller's own, also on music the caller may no longer see.
    /// </summary>
    public static async Task<IReadOnlyList<string>> GivenAsync(
        SubsonicCall call,
        IReadOnlyList<string> ids,
        IReadOnlyList<string> albumIds,
        IReadOnlyList<string> artistIds)
    {
        var targets = await ResolveIdsAsync(call, ids, MusicScope.Everything).ConfigureAwait(false);
        var named = ids.SelectMany(id => targets[id].Append(id)).Concat(albumIds).Distinct().ToList();
        var albums = await FindAlbumsAsync(call, named, MusicScope.Everything, forFolderViews: false)
            .ConfigureAwait(false);
        var folders = albums.Where(album => album.Folder is not null).Select(album => album.Folder!.Id);
        return named.Concat(folders).Concat(artistIds).Distinct().ToList();
    }

    /// <summary>What each <c>id</c> the library holds is marked as.</summary>
    private static async Task<ILookup<string, string>> ResolveIdsAsync(
        SubsonicCall call,
        IReadOnlyList<string> ids,
        MusicScope scope)
    {
        if (ids.Count == 0)
        {
            return ids.ToLookup(id => id);
        }

        var library = Library(call);
        var given = ids.ToHashSet();
        var inFolderViews = await FindAlbumsAsync(call, ids, scope, forFolderViews: true).ConfigureAwait(false);
        var byAlbumFolder = inFolderViews
            .Where(album => album.Folder is not null && given.Contains(album.Folder.Id))
            .Select(album => (Given: album.Folder!.Id, Target: album.Id))
            .ToList();
        var albumFolders = byAlbumFolder.Select(pair => pair.Given).ToHashSet();

        var songs = await library.FindSongsAsync(ids, scope, call.CancellationToken).ConfigureAwait(false);
        var albums = await FindAlbumsAsync(call, ids, scope, forFolderViews: false).ConfigureAwait(false);
        var artists = await library.FindArtistsAsync(ids, scope, call.CancellationToken).ConfigureAwait(false);
        var folders = await library.FindFoldersAsync(ids, scope, call.CancellationToken).ConfigureAwait(false);

        return songs.Select(song => song.Id)
            .Concat(albums.Select(album => album.Id).Where(given.Contains))
            .Concat(artists.Select(artist => artist.Id))
            .Concat(folders.Select(found => found.Folder.Id).Where(id => !albumFolders.Contains(id)))
            .Select(id => (Given: id, Target: id))
            .Concat(byAlbumFolder)
            .ToLookup(pair => pair.Given, pair => pair.Target);
    }

    private static Task<IReadOnlyList<AlbumSummary>> FindAlbumsAsync(
        SubsonicCall call,
        IReadOnlyList<string> ids,
        MusicScope scope,
        bool forFolderViews) =>
        ids.Count == 0
            ? Task.FromResult<IReadOnlyList<AlbumSummary>>([])
            : Library(call).GetAlbumsAsync(
                new AlbumQuery(new AlbumSelection.Among(ids), scope) { ForFolderViews = forFolderViews },
                call.CancellationToken);

    private static ILibraryLists Library(SubsonicCall call) => call.Services.GetRequiredService<ILibraryLists>();
}
