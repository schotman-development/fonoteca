using Fonoteca.Library.Scan;
using Fonoteca.Listening.Accounts;
using Fonoteca.OpenSubsonic.Protocol;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Fonoteca.OpenSubsonic.Scanning;

/// <summary>
/// The spec's Media library scanning category. Everybody may read the status; starting a scan takes
/// an admin or the settings role.
/// </summary>
public static class ScanEndpoints
{
    public static void MapScanEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapSubsonic("getScanStatus", GetScanStatusAsync);
        endpoints.MapSubsonic("startScan", StartScanAsync);
    }

    private static async Task<SubsonicPayload?> GetScanStatusAsync(SubsonicCall call)
    {
        var state = await ScanOf(call).GetStateAsync(call.Scope, call.CancellationToken).ConfigureAwait(false);
        return new("scanStatus", new ScanStatus { Scanning = state.IsScanning, Count = state.SongCount });
    }

    private static async Task<SubsonicPayload?> StartScanAsync(SubsonicCall call)
    {
        if (!call.Account.IsAdmin)
        {
            call.Demand(AccountRoles.Settings);
        }

        await ScanOf(call).StartAsync(call.CancellationToken).ConfigureAwait(false);
        return await GetScanStatusAsync(call).ConfigureAwait(false);
    }

    private static ILibraryScan ScanOf(SubsonicCall call) => call.Services.GetRequiredService<ILibraryScan>();
}
