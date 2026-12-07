using Fonoteca.Library.Browsing;
using Fonoteca.Library.Scan;
using Fonoteca.Listening.Accounts;
using Fonoteca.WebApi.Accounts;
using Fonoteca.WebApi.Session;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Fonoteca.WebApi.Library;

internal static class ScanEndpoints
{
    public static void MapScanEndpoints(this IEndpointRouteBuilder api)
    {
        api.MapGet("/library/scan", StatusAsync);
        api.MapPost("/library/scan", StartAsync);
    }

    internal sealed record ScanView(bool IsScanning, long SongCount);

    private static async Task<IResult> StatusAsync(HttpContext context, ILibraryScan scan)
    {
        var account = SignedInFilter.AccountOf(context);
        var state = await scan.GetStateAsync(new MusicScope(account.MusicRootIds), context.RequestAborted).ConfigureAwait(false);
        return Results.Ok(new ScanView(state.IsScanning, state.SongCount));
    }

    private static async Task<IResult> StartAsync(HttpContext context, ILibraryScan scan)
    {
        var account = SignedInFilter.AccountOf(context);
        if (!account.IsAdmin && !Problems.Has(account, AccountRoles.Settings))
        {
            return Problems.Forbidden();
        }

        await scan.StartAsync(context.RequestAborted).ConfigureAwait(false);
        return await StatusAsync(context, scan).ConfigureAwait(false);
    }
}
