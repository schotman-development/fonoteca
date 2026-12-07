using Fonoteca.Listening.Accounts;
using Microsoft.AspNetCore.Http;

namespace Fonoteca.WebApi.Session;

/// <summary>Lets through only a request with a live session, and leaves its account for the handler.</summary>
internal sealed class SignedInFilter : IEndpointFilter
{
    private const string AccountKey = "fonoteca.account";

    public static Account AccountOf(HttpContext context) => (Account)context.Items[AccountKey]!;

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var account = await SessionCookie.FindAccountAsync(context.HttpContext).ConfigureAwait(false);
        if (account is null)
        {
            return Results.Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Not signed in");
        }

        context.HttpContext.Items[AccountKey] = account;

        // The session slides on the server, so the cookie has to slide with it.
        SessionCookie.Write(context.HttpContext.Response, SessionCookie.Read(context.HttpContext.Request)!);
        return await next(context).ConfigureAwait(false);
    }
}
