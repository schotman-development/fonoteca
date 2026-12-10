using Fonoteca.Plugins;
using Fonoteca.WebApi.Accounts;
using Fonoteca.WebApi.Session;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Fonoteca.WebApi.Plugins;

/// <summary>
/// The plugins and their settings, for an administrator: a plugin runs with the server's full access, and
/// a setting may be a credential. A secret is never given back, only whether it is set.
/// </summary>
internal static class PluginEndpoints
{
    public static void MapPluginEndpoints(this IEndpointRouteBuilder api)
    {
        var plugins = api.MapGroup("/plugins");
        plugins.MapGet("/", ListAsync);
        plugins.MapPut("/{pluginId}/enabled", SetEnabledAsync);
        plugins.MapPut("/{pluginId}/settings", SetSettingsAsync);
    }

    internal sealed record Enabled(bool IsEnabled);

    /// <param name="Values">By setting name; null or empty takes the setting away, a name left out stays.</param>
    internal sealed record Settings(Dictionary<string, string?>? Values);

    private static async Task<IResult> ListAsync(HttpContext context, IPlugins plugins) =>
        Demand(context) ?? Results.Ok(await plugins.GetAllAsync(context.RequestAborted).ConfigureAwait(false));

    private static async Task<IResult> SetEnabledAsync(string pluginId, Enabled request, HttpContext context, IPlugins plugins) =>
        Demand(context)
        ?? (await plugins.SetEnabledAsync(pluginId, request.IsEnabled, context.RequestAborted).ConfigureAwait(false)
            ? Results.NoContent()
            : NoSuchPlugin());

    private static async Task<IResult> SetSettingsAsync(string pluginId, Settings request, HttpContext context, IPlugins plugins)
    {
        if (Demand(context) is { } refused)
        {
            return refused;
        }

        if (request.Values is null)
        {
            return Problems.Refused(StatusCodes.Status400BadRequest, "Settings are needed");
        }

        return await plugins.SetSettingsAsync(pluginId, request.Values, context.RequestAborted).ConfigureAwait(false) switch
        {
            SettingsOutcome.Done => Results.NoContent(),
            SettingsOutcome.NoSuchPlugin => NoSuchPlugin(),
            SettingsOutcome.UnknownSetting => Problems.Refused(StatusCodes.Status400BadRequest, "The plugin has no such setting"),
            SettingsOutcome.InvalidValue => Problems.Refused(StatusCodes.Status400BadRequest, "A value is at most 4096 characters, without NUL"),
            _ => Problems.Refused(StatusCodes.Status409Conflict, "There is no plugin secret key, so a secret cannot be kept: set Plugins:SecretKeyFile"),
        };
    }

    private static IResult? Demand(HttpContext context) => SignedInFilter.AccountOf(context).IsAdmin ? null : Problems.Forbidden();

    private static IResult NoSuchPlugin() => Problems.Refused(StatusCodes.Status404NotFound, "No such plugin");
}
