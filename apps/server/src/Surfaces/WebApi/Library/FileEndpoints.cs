using Fonoteca.Library.Catalogue;
using Fonoteca.WebApi.Accounts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Fonoteca.WebApi.Library;

/// <summary>The songs as a list, and the folders and files as they lie on disk. Reading only: nothing here changes a file.</summary>
internal static class FileEndpoints
{
    public static void MapFileEndpoints(this IEndpointRouteBuilder api)
    {
        api.MapGet("/library/songs", SongsAsync).Produces<Page<SongListEntry>>();
        api.MapGet("/library/folders", RootsAsync).Produces<FolderPage>();
        api.MapGet("/library/folders/{id}", FolderAsync).Produces<FolderPage>();
        api.MapGet("/library/files/{id}", FileAsync).Produces<FileRecord>();
    }

    private static async Task<IResult> SongsAsync(
        HttpContext context,
        ILibrarySongs songs,
        string? q,
        string? sort,
        int? offset,
        int? count)
    {
        SongSort? sortNamed = null;
        if ((CatalogueRequest.RefuseText(q) ?? CatalogueRequest.Parse(sort, out sortNamed)) is { } refused)
        {
            return refused;
        }

        var query = new SongListQuery(CatalogueRequest.ScopeOf(context))
        {
            Text = q ?? "",
            Sort = sortNamed ?? SongSort.Artist,
            Offset = CatalogueRequest.OffsetOf(offset),
            Count = Paging.ClampCount(count),
        };
        return Results.Ok(await songs.GetListAsync(query, context.RequestAborted).ConfigureAwait(false));
    }

    private static async Task<IResult> RootsAsync(HttpContext context, ILibraryFiles files) =>
        Results.Ok(await files.FindFolderAsync(null, CatalogueRequest.ScopeOf(context), context.RequestAborted).ConfigureAwait(false));

    private static async Task<IResult> FolderAsync(string id, HttpContext context, ILibraryFiles files) =>
        await files.FindFolderAsync(id, CatalogueRequest.ScopeOf(context), context.RequestAborted).ConfigureAwait(false) is { } folder
            ? Results.Ok(folder)
            : Problems.Refused(StatusCodes.Status404NotFound, "No such folder");

    private static async Task<IResult> FileAsync(string id, HttpContext context, ILibraryFiles files) =>
        await files.FindFileAsync(id, CatalogueRequest.ScopeOf(context), context.RequestAborted).ConfigureAwait(false) is { } file
            ? Results.Ok(file)
            : Problems.Refused(StatusCodes.Status404NotFound, "No such file");
}
