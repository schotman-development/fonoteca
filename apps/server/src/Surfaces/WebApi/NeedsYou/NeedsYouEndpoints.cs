using Fonoteca.Kernel.NeedsYou;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Fonoteca.WebApi.NeedsYou;

/// <summary>What the library cannot settle alone: the counts, and the one number the sidebar polls.</summary>
internal static class NeedsYouEndpoints
{
    public static void MapNeedsYouEndpoints(this IEndpointRouteBuilder api)
    {
        var needsYou = api.MapGroup("/needs-you");
        needsYou.MapGet("/", CountsAsync).Produces<NeedsYouView>();
        needsYou.MapGet("/count", TotalAsync).Produces<TotalView>();
        needsYou.MapQueueEndpoints();
        needsYou.MapUnidentifiedEndpoints();
    }

    internal sealed record NeedsYouView(IReadOnlyList<NeedCount> Kinds, int Total);

    internal sealed record TotalView(int Total);

    private static async Task<IResult> CountsAsync(HttpContext context, INeedsYou needsYou)
    {
        var counts = await needsYou.CountAsync(context.RequestAborted).ConfigureAwait(false);
        return Results.Ok(new NeedsYouView(counts.Kinds, counts.Total));
    }

    private static async Task<IResult> TotalAsync(HttpContext context, INeedsYou needsYou) =>
        Results.Ok(new TotalView((await needsYou.CountAsync(context.RequestAborted).ConfigureAwait(false)).Total));
}
