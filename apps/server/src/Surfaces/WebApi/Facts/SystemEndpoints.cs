using Fonoteca.Kernel.Facts;
using Fonoteca.WebApi.Session;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Fonoteca.WebApi.Facts;

/// <summary>The server's settings a screen shows. Which providers lack a secret is for an administrator.</summary>
internal static class SystemEndpoints
{
    public static void MapSystemEndpoints(this IEndpointRouteBuilder api) =>
        api.MapGet("/system", GetAsync).Produces<SystemFacts>();

    private static async Task<IResult> GetAsync(HttpContext context, ISystemFacts system)
    {
        var facts = await system.GetAsync(context.RequestAborted).ConfigureAwait(false);
        return Results.Ok(SignedInFilter.AccountOf(context).IsAdmin ? facts : facts with { ProviderSecrets = [] });
    }
}
