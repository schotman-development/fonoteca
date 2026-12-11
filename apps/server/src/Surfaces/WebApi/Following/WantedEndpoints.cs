using Fonoteca.Acquisition.Wanted;
using Fonoteca.Sdk.Downloads;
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
        wanted.MapPost("/wants", WantAsync);
        wanted.MapDelete("/wants", UnwantAsync);
        wanted.MapGet("/offers/{providerId}/{albumId}", OfferAsync);
        wanted.MapPost("/dismissals", DismissAsync);
        wanted.MapDelete("/dismissals", RestoreAsync);
    }

    internal sealed record Album(string? Artist, string? Title);

    private static async Task<IResult> WantAsync(NewWant request, HttpContext context, IWanted wanted) =>
        await wanted.WantAsync(SignedInFilter.AccountOf(context).Id, request, context.RequestAborted).ConfigureAwait(false) switch
        {
            WantOutcome.Added => Results.NoContent(),
            WantOutcome.AlreadyWanted => Problems.Refused(StatusCodes.Status409Conflict, "The account wants that album already"),
            WantOutcome.TooMany => Problems.Refused(StatusCodes.Status409Conflict, "The account wants as many albums as it may"),
            _ => Problems.Refused(StatusCodes.Status400BadRequest, "An artist and a title of 1 to 200 characters without control characters, a year of four digits and a MusicBrainz id are needed"),
        };

    private static async Task<IResult> UnwantAsync(string? artist, string? title, HttpContext context, IWanted wanted) =>
        await wanted.UnwantAsync(SignedInFilter.AccountOf(context).Id, artist ?? "", title ?? "", context.RequestAborted).ConfigureAwait(false)
            ? Results.NoContent()
            : Problems.Refused(StatusCodes.Status404NotFound, "The account does not want that album");

    /// <summary>The row the person opened: a provider's album, with which of its tracks the held album has.</summary>
    private static async Task<IResult> OfferAsync(string providerId, string albumId, string? heldAlbumId, HttpContext context, IWanted wanted)
    {
        try
        {
            return await wanted.FindOfferAsync(providerId, albumId, heldAlbumId, context.RequestAborted).ConfigureAwait(false) is { } offer
                ? Results.Ok(offer)
                : Problems.Refused(StatusCodes.Status404NotFound, "No such provider or album");
        }
        catch (ProviderException failed)
        {
            return Problems.Refused(StatusCodes.Status502BadGateway, failed.Message);
        }
    }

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
