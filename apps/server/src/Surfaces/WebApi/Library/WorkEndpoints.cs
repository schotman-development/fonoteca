using Fonoteca.Acquisition.Follow;
using Fonoteca.Library.Catalogue;
using Fonoteca.Library.Works;
using Fonoteca.WebApi.Accounts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Fonoteca.WebApi.Library;

/// <summary>The works and composers the songs' tags name, listed and opened within the caller's folders.</summary>
internal static class WorkEndpoints
{
    public static void MapWorkEndpoints(this IEndpointRouteBuilder api)
    {
        var works = api.MapGroup("/library/works");
        works.MapGet("/", ListWorksAsync).Produces<Page<WorkListEntry>>();
        works.MapGet("/{id}", FindWorkAsync).Produces<WorkRecord>();

        var composers = api.MapGroup("/library/composers");
        composers.MapGet("/", ListComposersAsync).Produces<Page<ComposerListEntry>>();
        composers.MapGet("/{id}", FindComposerAsync).Produces<ComposerRecord>();
    }

    private static async Task<IResult> ListWorksAsync(
        HttpContext context,
        ILibraryWorks works,
        string? q,
        string? sort,
        int? offset,
        int? count)
    {
        WorkSort? sortNamed = null;
        if ((CatalogueRequest.RefuseText(q) ?? CatalogueRequest.Parse(sort, out sortNamed)) is { } refused)
        {
            return refused;
        }

        var query = new WorkListQuery(CatalogueRequest.ScopeOf(context))
        {
            Text = q ?? "",
            Sort = sortNamed ?? WorkSort.Title,
            Offset = CatalogueRequest.OffsetOf(offset),
            Count = Paging.ClampCount(count),
        };
        return Results.Ok(await works.GetListAsync(query, context.RequestAborted).ConfigureAwait(false));
    }

    private static async Task<IResult> FindWorkAsync(string id, HttpContext context, ILibraryWorks works) =>
        await works.FindAsync(id, CatalogueRequest.ScopeOf(context), context.RequestAborted).ConfigureAwait(false) is { } record
            ? Results.Ok(record)
            : Problems.Refused(StatusCodes.Status404NotFound, "No such work");

    private static async Task<IResult> ListComposersAsync(
        HttpContext context,
        ILibraryComposers composers,
        IFollows follows,
        string? q,
        string? show,
        string? sort,
        int? offset,
        int? count)
    {
        ComposerShow? showNamed = null;
        ComposerSort? sortNamed = null;
        if ((CatalogueRequest.RefuseText(q)
            ?? CatalogueRequest.Parse(show, out showNamed)
            ?? CatalogueRequest.Parse(sort, out sortNamed)) is { } refused)
        {
            return refused;
        }

        var followed = (await follows.GetAsync(CatalogueRequest.AccountIdOf(context), context.RequestAborted).ConfigureAwait(false))
            .Select(follow => follow.Name)
            .ToList();
        var query = new ComposerListQuery(CatalogueRequest.ScopeOf(context), followed)
        {
            Text = q ?? "",
            Show = showNamed ?? ComposerShow.All,
            Sort = sortNamed ?? ComposerSort.Name,
            Offset = CatalogueRequest.OffsetOf(offset),
            Count = Paging.ClampCount(count),
        };
        return Results.Ok(await composers.GetListAsync(query, context.RequestAborted).ConfigureAwait(false));
    }

    private static async Task<IResult> FindComposerAsync(string id, HttpContext context, ILibraryComposers composers) =>
        await composers.FindAsync(id, CatalogueRequest.ScopeOf(context), context.RequestAborted).ConfigureAwait(false) is { } record
            ? Results.Ok(record)
            : Problems.Refused(StatusCodes.Status404NotFound, "No such composer");
}
