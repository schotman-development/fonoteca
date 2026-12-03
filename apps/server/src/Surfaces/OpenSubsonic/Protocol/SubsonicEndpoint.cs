using Fonoteca.Listening.Accounts;
using Fonoteca.OpenSubsonic.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Fonoteca.OpenSubsonic.Protocol;

/// <summary>What a method that needs an account is given.</summary>
public sealed record SubsonicCall(
    Account Account,
    SubsonicParameters Parameters,
    IServiceProvider Services,
    CancellationToken CancellationToken);

/// <summary>
/// Maps a method under <c>/rest</c>, with and without <c>.view</c>, and does what every request
/// goes through: parameters, version, sign-in, the envelope and the errors.
/// </summary>
public static partial class SubsonicEndpoint
{
    private static readonly string[] Verbs = [HttpMethods.Get, HttpMethods.Post];

    public static void MapSubsonic(
        this IEndpointRouteBuilder endpoints,
        string method,
        Func<SubsonicCall, Task<SubsonicPayload?>> handle) =>
        endpoints.Map(method, async (context, parameters) =>
        {
            parameters.Require("c");
            ProtocolVersion.EnsureSupported(parameters.Require("v"));
            var authentication = context.RequestServices.GetRequiredService<SubsonicAuthentication>();
            var address = context.Connection.RemoteIpAddress?.ToString() ?? string.Empty;
            var account = await authentication
                .SignInAsync(parameters, address, context.RequestAborted)
                .ConfigureAwait(false);
            var call = new SubsonicCall(account, parameters, context.RequestServices, context.RequestAborted);
            return await handle(call).ConfigureAwait(false);
        });

    /// <summary>A method anybody may call, with no parameters required.</summary>
    public static void MapPublicSubsonic(
        this IEndpointRouteBuilder endpoints,
        string method,
        Func<SubsonicPayload?> handle) =>
        endpoints.Map(method, (_, _) => Task.FromResult(handle()));

    private static void Map(
        this IEndpointRouteBuilder endpoints,
        string method,
        Func<HttpContext, SubsonicParameters, Task<SubsonicPayload?>> handle)
    {
        RequestDelegate respond = context => RespondAsync(context, handle);
        foreach (var path in new[] { $"/rest/{method}", $"/rest/{method}.view" })
        {
            endpoints.MapMethods(path, Verbs, respond).AllowAnonymous();
        }
    }

    private static async Task RespondAsync(
        HttpContext context,
        Func<HttpContext, SubsonicParameters, Task<SubsonicPayload?>> handle)
    {
        // What an error is written as until the request has said otherwise.
        var format = ResponseFormat.Xml;
        try
        {
            format = ResponseFormat.ForErrors(SubsonicParameters.FromQuery(context.Request));
            var parameters = await SubsonicParameters.ReadAsync(context.Request).ConfigureAwait(false);
            format = ResponseFormat.ForErrors(parameters);
            format = ResponseFormat.From(parameters);

            var payload = await handle(context, parameters).ConfigureAwait(false);
            await ResponseWriter.WriteAsync(context, format, SubsonicResponse.Succeeded(payload)).ConfigureAwait(false);
        }
        catch (SubsonicException error)
        {
            await ResponseWriter.WriteAsync(context, format, SubsonicResponse.Failed(error)).ConfigureAwait(false);
        }
        catch (Exception exception) when (!context.RequestAborted.IsCancellationRequested
                                          && !context.Response.HasStarted)
        {
            var logger = context.RequestServices.GetRequiredService<ILoggerFactory>()
                .CreateLogger(typeof(SubsonicEndpoint).FullName!);
            LogFailure(logger, exception, context.Request.Path);
            var error = new SubsonicException(SubsonicErrorCode.Generic, "Internal server error.");
            await ResponseWriter.WriteAsync(context, format, SubsonicResponse.Failed(error)).ConfigureAwait(false);
        }
    }

    // The path only: the query string carries credentials.
    [LoggerMessage(Level = LogLevel.Error, Message = "OpenSubsonic request to {Path} failed")]
    private static partial void LogFailure(ILogger logger, Exception exception, PathString path);
}
