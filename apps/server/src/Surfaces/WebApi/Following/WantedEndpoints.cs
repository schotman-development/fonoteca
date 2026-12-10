using Fonoteca.Acquisition.Wanted;
using Fonoteca.WebApi.Accounts;
using Fonoteca.WebApi.Session;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Fonoteca.WebApi.Following;

/// <summary>What the artists the signed-in account follows have out that the library lacks. Fetching it is a download's, for an administrator.</summary>
internal static class WantedEndpoints
{
    public static void MapWantedEndpoints(this IEndpointRouteBuilder api)
    {
        var wanted = api.MapGroup("/wanted");
        wanted.MapGet("/", GetAsync);
        wanted.MapPost("/refresh", RefreshAsync);
        wanted.MapPost("/dismissals", DismissAsync);
        wanted.MapDelete("/dismissals", RestoreAsync);
    }

    internal sealed record Album(string? Artist, string? Title);

    private static async Task<IResult> GetAsync(HttpContext context, IWanted wanted) =>
        Results.Ok(await wanted.GetAsync(SignedInFilter.AccountOf(context).Id, context.RequestAborted).ConfigureAwait(false));

    private static async Task<IResult> RefreshAsync(HttpContext context, IWanted wanted)
    {
        await wanted.RefreshAsync(SignedInFilter.AccountOf(context).Id, context.RequestAborted).ConfigureAwait(false);
        return Results.NoContent();
    }

    private static async Task<IResult> DismissAsync(Album request, HttpContext context, IWanted wanted) =>
        await wanted.DismissAsync(SignedInFilter.AccountOf(context).Id, request.Artist ?? "", request.Title ?? "", context.RequestAborted).ConfigureAwait(false)
            ? Results.NoContent()
            : Problems.Refused(StatusCodes.Status400BadRequest, "An artist and a title of 1 to 200 characters, without control characters, are needed");

    private static async Task<IResult> RestoreAsync(string? artist, string? title, HttpContext context, IWanted wanted) =>
        await wanted.RestoreAsync(SignedInFilter.AccountOf(context).Id, artist ?? "", title ?? "", context.RequestAborted).ConfigureAwait(false)
            ? Results.NoContent()
            : Problems.Refused(StatusCodes.Status404NotFound, "The account has not dismissed that album");
}
