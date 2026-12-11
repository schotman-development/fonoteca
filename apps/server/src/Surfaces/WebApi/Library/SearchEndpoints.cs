using Fonoteca.Library.Catalogue;
using Fonoteca.Library.Statistics;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Fonoteca.WebApi.Library;

/// <summary>One search over artists, albums, songs and works, and Home's counts.</summary>
internal static class SearchEndpoints
{
    public static void MapSearchEndpoints(this IEndpointRouteBuilder api)
    {
        api.MapGet("/library/search", SearchAsync).Produces<IReadOnlyList<SearchHit>>();
        api.MapGet("/library/summary", SummaryAsync).Produces<LibraryFigures>();
    }

    private static async Task<IResult> SearchAsync(
        HttpContext context,
        ILibraryFind find,
        string? q,
        string? kind,
        int? offset,
        int? count)
    {
        SearchKind? kindNamed = null;
        if ((CatalogueRequest.RefuseText(q) ?? CatalogueRequest.Parse(kind, out kindNamed)) is { } refused)
        {
            return refused;
        }

        if (string.IsNullOrWhiteSpace(q))
        {
            return Results.Ok(Array.Empty<SearchHit>());
        }

        var query = new FindQuery(
            q,
            kindNamed is { } only ? [only] : null,
            CatalogueRequest.OffsetOf(offset),
            Paging.ClampCount(count),
            CatalogueRequest.ScopeOf(context));
        return Results.Ok(await find.SearchAsync(query, context.RequestAborted).ConfigureAwait(false));
    }

    private static async Task<IResult> SummaryAsync(HttpContext context, ILibraryStatistics statistics) =>
        Results.Ok(await statistics.GetAsync(CatalogueRequest.ScopeOf(context), context.RequestAborted).ConfigureAwait(false));
}
