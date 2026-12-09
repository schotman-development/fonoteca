using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace Fonoteca.WebApi.Session;

/// <summary>
/// Refuses a request that changes something and was made by a page of another site. The cookie is
/// SameSite=Strict already; this is the second lock, for a browser that does not honour that.
/// </summary>
internal sealed class SameSiteOnlyFilter : IEndpointFilter
{
    public ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next) =>
        IsFromAnotherSite(context.HttpContext.Request)
            ? ValueTask.FromResult<object?>(Results.Problem(statusCode: StatusCodes.Status403Forbidden, title: "Cross-site request"))
            : next(context);

    internal static bool IsFromAnotherSite(HttpRequest request)
    {
        if (HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method) || HttpMethods.IsOptions(request.Method))
        {
            return false;
        }

        if (request.Headers.TryGetValue("Sec-Fetch-Site", out var site) && site.ToString() is not ("same-origin" or "none"))
        {
            return true;
        }

        // A request with neither header passes: only a browser sends them, and a client that is not one (a script,
        // a native app) must keep working (Chris's decision, 2026-12-09).
        // Where there is an Origin it must be this server, the way the browser reached it.
        return request.Headers.TryGetValue("Origin", out var origin)
            && !(Uri.TryCreate(origin, UriKind.Absolute, out var from)
                 && string.Equals(from.Authority, request.Host.ToUriComponent(), StringComparison.OrdinalIgnoreCase));
    }
}
