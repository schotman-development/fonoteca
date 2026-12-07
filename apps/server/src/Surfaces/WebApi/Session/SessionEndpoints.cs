using Fonoteca.Listening.Accounts;
using Fonoteca.WebApi.Accounts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Fonoteca.WebApi.Session;

internal static class SessionEndpoints
{
    public static void MapSessionEndpoints(this IEndpointRouteBuilder api)
    {
        api.MapPost("/session", SignInAsync);
        api.MapGet("/session", (Func<HttpContext, Task<IResult>>)ReadAsync);
        api.MapDelete("/session", SignOutAsync);
    }

    internal sealed record SignInRequest(string? Username, string? Password);

    private static async Task<IResult> SignInAsync(
        SignInRequest request,
        HttpContext context,
        IAccountAuthentication authentication,
        SignInLimiter limiter,
        ISessions sessions)
    {
        if (string.IsNullOrEmpty(request.Username) || string.IsNullOrEmpty(request.Password))
        {
            return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "A username and a password are needed");
        }

        // The same key the OpenSubsonic door uses, so guessing at one is guessing at both.
        var key = $"{context.Connection.RemoteIpAddress}\n{request.Username.ToUpperInvariant()}";
        var account = await limiter
            .CheckAsync(
                key,
                () => authentication.VerifyPasswordAsync(request.Username, request.Password, context.RequestAborted),
                context.RequestAborted)
            .ConfigureAwait(false);
        if (account is null)
        {
            // A lockout is answered as a wrong password, so it reveals nothing.
            return Results.Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Wrong username or password");
        }

        SessionCookie.Write(context.Response, await sessions.StartAsync(account, context.RequestAborted).ConfigureAwait(false));
        return Results.Ok(AccountView.Of(account));
    }

    private static async Task<IResult> ReadAsync(HttpContext context) =>
        await SessionCookie.FindAccountAsync(context).ConfigureAwait(false) is { } account
            ? Results.Ok(AccountView.Of(account))
            : Results.Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Not signed in");

    private static async Task<IResult> SignOutAsync(HttpContext context, ISessions sessions)
    {
        if (SessionCookie.Read(context.Request) is { } token)
        {
            await sessions.EndAsync(token, context.RequestAborted).ConfigureAwait(false);
        }

        SessionCookie.Clear(context.Response);
        return Results.NoContent();
    }
}
