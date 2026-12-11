using Fonoteca.Library.Duplicates;
using Fonoteca.Library.Incomplete;
using Fonoteca.Library.Needs;
using Fonoteca.Library.Quality.Integrity;
using Fonoteca.WebApi.Accounts;
using Fonoteca.WebApi.Session;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Fonoteca.WebApi.NeedsYou;

/// <summary>
/// The queues the library settles with a person: duplicates, incomplete albums and damaged files. Each
/// is a list, one question with its place in the queue, and an answer. Questions are the library's, not
/// an account's folders', so an answer is an administrator's.
/// </summary>
internal static class QueueEndpoints
{
    public static void MapQueueEndpoints(this IEndpointRouteBuilder needsYou)
    {
        var duplicates = needsYou.MapGroup("/duplicates");
        MapReading<DuplicateQuestion, IDuplicates>(duplicates, (source, token) => source.ListAsync(token), (source, id, token) => source.FindAsync(id, token));
        duplicates.MapPost("/{id}/decision", (HttpContext context, string id, KeepCopyRequest body) =>
            AnswerAsync<IDuplicates>(context, (source, token) => source.KeepAsync(id, body.CopyId, token)))
            .Produces<Answered>();

        var incomplete = needsYou.MapGroup("/incomplete");
        MapReading<IncompleteQuestion, IIncompleteAlbums>(incomplete, (source, token) => source.ListAsync(token), (source, id, token) => source.FindAsync(id, token));
        incomplete.MapPost("/{id}/decision", (HttpContext context, string id) =>
            AnswerAsync<IIncompleteAlbums>(context, (source, token) => source.AcceptAsync(id, token)))
            .Produces<Answered>();

        var damaged = needsYou.MapGroup("/damaged");
        MapReading<DamagedQuestion, IDamagedFiles>(damaged, (source, token) => source.ListAsync(token), (source, id, token) => source.FindAsync(id, token));
        damaged.MapPost("/{id}/decision", (HttpContext context, string id) =>
            AnswerAsync<IDamagedFiles>(context, (source, token) => source.LeaveOutAsync(id, token)))
            .Produces<Answered>();
    }

    /// <param name="CopyId">One of the question's copies: the one that stays.</param>
    internal sealed record KeepCopyRequest(string CopyId);

    internal static void MapReading<TQuestion, TSource>(
        RouteGroupBuilder queue,
        Func<TSource, CancellationToken, Task<IReadOnlyList<TQuestion>>> list,
        Func<TSource, string, CancellationToken, Task<QueuePlace<TQuestion>?>> find)
        where TQuestion : IQuestion
        where TSource : notnull
    {
        queue.MapGet("/", (Func<HttpContext, Task<IResult>>)(context => ListAsync(context, list)))
            .Produces<IReadOnlyList<TQuestion>>();
        queue.MapGet("/{id}", async (HttpContext context, string id) =>
            await find(context.RequestServices.GetRequiredService<TSource>(), id, context.RequestAborted).ConfigureAwait(false) is { } place
                ? Results.Ok(place)
                : NotOpen())
            .Produces<QueuePlace<TQuestion>>();
    }

    private static async Task<IResult> ListAsync<TQuestion, TSource>(HttpContext context, Func<TSource, CancellationToken, Task<IReadOnlyList<TQuestion>>> list)
        where TSource : notnull =>
        Results.Ok(await list(context.RequestServices.GetRequiredService<TSource>(), context.RequestAborted).ConfigureAwait(false));

    private static async Task<IResult> AnswerAsync<TSource>(HttpContext context, Func<TSource, CancellationToken, Task<Answered?>> answer)
        where TSource : notnull
    {
        if (AdminRefusal(context) is { } refused)
        {
            return refused;
        }

        return await answer(context.RequestServices.GetRequiredService<TSource>(), context.RequestAborted).ConfigureAwait(false) is { } answered
            ? Results.Ok(answered)
            : NotOpen();
    }

    /// <summary>Answering is an administrator's: the questions are the library's, not an account's.</summary>
    internal static IResult? AdminRefusal(HttpContext context) =>
        SignedInFilter.AccountOf(context).IsAdmin ? null : Problems.Forbidden();

    internal static IResult NotOpen() => Problems.Refused(StatusCodes.Status404NotFound, "The question is not open");
}
