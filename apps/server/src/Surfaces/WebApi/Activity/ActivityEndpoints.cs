using Fonoteca.Kernel.Events;
using Fonoteca.WebApi.Accounts;
using Fonoteca.WebApi.Session;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Fonoteca.WebApi.Activity;

/// <summary>What the server did, a day at a time, and stepping a change back.</summary>
internal static class ActivityEndpoints
{
    private const int DefaultDays = 3;
    private const int MostDays = 14;
    private const int GreatestOffsetMinutes = 14 * 60;

    public static void MapActivityEndpoints(this IEndpointRouteBuilder api)
    {
        var activity = api.MapGroup("/activity");
        activity.MapGet("/", GetAsync).Produces<ActivityPage>();
        activity.MapPost("/{id}/undo", UndoAsync);
    }

    private static async Task<IResult> GetAsync(
        DateTimeOffset? before,
        int? days,
        int? utcOffsetMinutes,
        string? album,
        string? folder,
        HttpContext context,
        IActivity activity)
    {
        var offset = utcOffsetMinutes ?? 0;
        if (days is < 1 or > MostDays || Math.Abs(offset) > GreatestOffsetMinutes || (album is not null && folder is not null))
        {
            return Problems.Refused(
                StatusCodes.Status400BadRequest,
                $"Days are 1 to {MostDays}, the offset within {GreatestOffsetMinutes} minutes, and only one of album and folder is asked");
        }

        EventScope? scope = album is not null ? new(EventScopeKind.Album, album)
            : folder is not null ? new(EventScopeKind.Folder, folder)
            : null;
        return Results.Ok(await activity.GetPageAsync(
            new ActivityQuery(before, days ?? DefaultDays, offset, scope), context.RequestAborted).ConfigureAwait(false));
    }

    private static async Task<IResult> UndoAsync(string id, HttpContext context, IActivity activity)
    {
        if (!SignedInFilter.AccountOf(context).IsAdmin)
        {
            return Problems.Forbidden();
        }

        var undo = await activity.UndoAsync(id, context.RequestAborted).ConfigureAwait(false);
        return undo.Result switch
        {
            ActivityUndoResult.Undone or ActivityUndoResult.AlreadyUndone => Results.NoContent(),
            ActivityUndoResult.NotFound => Problems.Refused(StatusCodes.Status404NotFound, "No such event"),
            ActivityUndoResult.Refused => Problems.Refused(StatusCodes.Status409Conflict, undo.Reason ?? "The change could not be stepped back"),
            _ => Problems.Refused(StatusCodes.Status409Conflict, undo.Reason ?? "That event offers no undo"),
        };
    }
}
