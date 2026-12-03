using Fonoteca.Library.Browsing;
using Fonoteca.Library.Lists;
using Fonoteca.Library.Search;
using Fonoteca.OpenSubsonic.Annotation;
using Fonoteca.OpenSubsonic.Browsing;
using Fonoteca.OpenSubsonic.Lists;
using Fonoteca.OpenSubsonic.Media;
using Fonoteca.OpenSubsonic.Protocol;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Fonoteca.OpenSubsonic.Searching;

/// <summary>
/// The spec's Searching category. <c>search2</c> belongs to the folder views and <c>search3</c> to
/// artists and albums. The deprecated <c>search</c> is not served.
/// </summary>
public static class SearchEndpoints
{
    private const int DefaultCount = 20;

    // What some clients send for an empty query, and Navidrome takes as one.
    private const string QuotedNothing = "\"\"";

    public static void MapSearchEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapSubsonic("search2", Search2Async);
        endpoints.MapSubsonic("search3", Search3Async);
    }

    private static async Task<SubsonicPayload?> Search2Async(SubsonicCall call)
    {
        var text = ReadText(call.Parameters);
        var rootId = await call.ReadRootIdAsync().ConfigureAwait(false);
        var folders = await SearchAsync(
                ReadPage(call.Parameters, "artist", text, rootId),
                query => Library(call).SearchArtistFoldersAsync(query, call.CancellationToken))
            .ConfigureAwait(false);
        var albums = await SearchAlbumsAsync(call, text, rootId, forFolderViews: true).ConfigureAwait(false);
        var marks = await AccountMarks.ReadAsync(call).ConfigureAwait(false);
        var songs = await SearchSongsAsync(call, text, rootId, marks).ConfigureAwait(false);

        return new("searchResult2", new SearchResult2
        {
            Artist = folders.Select(folder => FolderMapping.ToArtist(folder, marks)).ToList(),
            Album = AlbumEntryMapping.ToFolderEntries(albums, marks).ToList(),
            Song = songs,
        });
    }

    private static async Task<SubsonicPayload?> Search3Async(SubsonicCall call)
    {
        var text = ReadText(call.Parameters);
        var rootId = await call.ReadRootIdAsync().ConfigureAwait(false);
        var artists = await SearchAsync(
                ReadPage(call.Parameters, "artist", text, rootId),
                query => Library(call).SearchArtistsAsync(query, call.CancellationToken))
            .ConfigureAwait(false);
        var albums = await SearchAlbumsAsync(call, text, rootId, forFolderViews: false).ConfigureAwait(false);
        var marks = await AccountMarks.ReadAsync(call).ConfigureAwait(false);
        var songs = await SearchSongsAsync(call, text, rootId, marks).ConfigureAwait(false);

        return new("searchResult3", new SearchResult3
        {
            Artist = artists.Select(artist => CatalogueMapping.ToArtist(artist, marks)).ToList(),
            Album = albums.Select(album => CatalogueMapping.ToAlbum(album, marks)).ToList(),
            Song = songs,
        });
    }

    private static Task<IReadOnlyList<AlbumSummary>> SearchAlbumsAsync(
        SubsonicCall call,
        string text,
        int? rootId,
        bool forFolderViews) =>
        SearchAsync(
            ReadPage(call.Parameters, "album", text, rootId),
            page => call.Services.GetRequiredService<ILibraryLists>().GetAlbumsAsync(
                new AlbumQuery(new AlbumSelection.Matching(page.Text))
                {
                    ForFolderViews = forFolderViews,
                    Offset = page.Offset,
                    Count = page.Count,
                    RootId = page.RootId,
                },
                call.CancellationToken));

    private static async Task<IReadOnlyList<Child>> SearchSongsAsync(
        SubsonicCall call,
        string text,
        int? rootId,
        AccountMarks marks)
    {
        var songs = await SearchAsync(
                ReadPage(call.Parameters, "song", text, rootId),
                query => Library(call).SearchSongsAsync(query, call.CancellationToken))
            .ConfigureAwait(false);
        return songs.Select(song => SongMapping.ToChild(song, marks)).ToList();
    }

    // A client asks for none of a kind with a count of zero, so the library is not asked for it.
    private static Task<IReadOnlyList<T>> SearchAsync<T>(
        SearchQuery query,
        Func<SearchQuery, Task<IReadOnlyList<T>>> search) =>
        query.Count == 0 ? Task.FromResult<IReadOnlyList<T>>([]) : search(query);

    /// <summary>One kind's page, from its <c>Count</c> and <c>Offset</c> arguments.</summary>
    private static SearchQuery ReadPage(SubsonicParameters parameters, string kind, string text, int? rootId) =>
        new(text, parameters.FindOffset($"{kind}Offset"), parameters.FindCount($"{kind}Count", DefaultCount))
        {
            RootId = rootId,
        };

    // The query must be there but may be empty, which asks for everything. A trailing `*` is a
    // wildcard some clients add, dropped as Navidrome drops it.
    private static string ReadText(SubsonicParameters parameters)
    {
        if (!parameters.Has("query"))
        {
            throw SubsonicException.MissingParameter("query");
        }

        var text = parameters.Find("query")!;
        return text == QuotedNothing ? string.Empty : text.TrimEnd('*');
    }

    private static ILibrarySearch Library(SubsonicCall call) => call.Services.GetRequiredService<ILibrarySearch>();
}
