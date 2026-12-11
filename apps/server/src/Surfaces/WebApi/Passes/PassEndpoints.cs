using Fonoteca.Kernel.Jobs;
using Fonoteca.WebApi.Accounts;
using Fonoteca.WebApi.Session;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Fonoteca.WebApi.Passes;

/// <summary>The one seven-step flow, for the sidebar, Home and Activity alike, and starting it.</summary>
internal static class PassEndpoints
{
    public static void MapPassEndpoints(this IEndpointRouteBuilder api)
    {
        var passes = api.MapGroup("/passes");
        passes.MapGet("/", GetAsync).Produces<FlowStatus>();
        passes.MapGet("/flow", GetFlowAsync).Produces<FlowView>();
        passes.MapPost("/flow", StartFlowAsync);
    }

    /// <param name="Pass">One of the seven steps to run on its own; null runs the whole flow.</param>
    internal sealed record StartFlow(string? Pass);

    private static async Task<IResult> GetAsync(HttpContext context, IPasses passes) =>
        Results.Ok(await passes.GetAsync(context.RequestAborted).ConfigureAwait(false));

    private static async Task<IResult> GetFlowAsync(HttpContext context, IFlow flow) =>
        Results.Ok(await flow.GetAsync(context.RequestAborted).ConfigureAwait(false));

    private static async Task<IResult> StartFlowAsync(StartFlow? request, HttpContext context, IFlow flow)
    {
        if (!SignedInFilter.AccountOf(context).IsAdmin)
        {
            return Problems.Forbidden();
        }

        return await flow.StartAsync(request?.Pass, context.RequestAborted).ConfigureAwait(false) switch
        {
            FlowStart.Started => Results.Accepted(),
            FlowStart.UnknownStep => Problems.Refused(StatusCodes.Status400BadRequest, "That is not one of the seven steps"),
            FlowStart.NotAvailable => Problems.Refused(StatusCodes.Status409Conflict, "No module runs that step yet"),
            _ => Problems.Refused(StatusCodes.Status409Conflict, "The flow is already running"),
        };
    }
}
