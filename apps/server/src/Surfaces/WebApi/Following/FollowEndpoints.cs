using Fonoteca.Acquisition.Follow;
using Fonoteca.WebApi.Accounts;
using Fonoteca.WebApi.Session;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Fonoteca.WebApi.Following;

/// <summary>The artists the signed-in account follows; each account's own, for any account.</summary>
internal static class FollowEndpoints
{
    public static void MapFollowEndpoints(this IEndpointRouteBuilder api)
    {
        var follows = api.MapGroup("/follows");
        follows.MapGet("/", ListAsync);
        follows.MapPost("/", AddAsync);
        follows.MapDelete("/", RemoveAsync);
    }

    internal sealed record NewFollow(string? Name);

    private static async Task<IResult> ListAsync(HttpContext context, IFollows follows) =>
        Results.Ok(await follows.GetAsync(SignedInFilter.AccountOf(context).Id, context.RequestAborted).ConfigureAwait(false));

    private static async Task<IResult> AddAsync(NewFollow request, HttpContext context, IFollows follows) =>
        await follows.AddAsync(SignedInFilter.AccountOf(context).Id, request.Name ?? "", context.RequestAborted).ConfigureAwait(false) switch
        {
            FollowOutcome.Added => Results.NoContent(),
            FollowOutcome.AlreadyFollowed => Results.NoContent(),
            FollowOutcome.TooMany => Problems.Refused(StatusCodes.Status409Conflict, "The account follows as many artists as it may"),
            _ => Problems.Refused(StatusCodes.Status400BadRequest, "A name of 1 to 200 characters, without control characters, is needed"),
        };

    private static async Task<IResult> RemoveAsync(string? name, HttpContext context, IFollows follows) =>
        await follows.RemoveAsync(SignedInFilter.AccountOf(context).Id, name ?? "", context.RequestAborted).ConfigureAwait(false)
            ? Results.NoContent()
            : Problems.Refused(StatusCodes.Status404NotFound, "The account does not follow that artist");
}
