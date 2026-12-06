using Fonoteca.Library.Browsing;
using Fonoteca.Listening.Accounts;
using Fonoteca.OpenSubsonic.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Net.Http.Headers;

namespace Fonoteca.OpenSubsonic.Protocol;

/// <summary>What a method that needs an account is given.</summary>
public sealed record SubsonicCall(
    Account Account,
    SubsonicParameters Parameters,
    IServiceProvider Services,
    string RestAddress,
    CancellationToken CancellationToken)
{
    /// <summary>The music the caller may see.</summary>
    public MusicScope Scope => new(Account.MusicRootIds);

    /// <summary>Refuses a caller without the role.</summary>
    public void Demand(AccountRoles role)
    {
        if (!Account.Roles.HasFlag(role))
        {
            throw SubsonicException.NotAuthorized();
        }
    }
}

/// <summary>
/// Maps a method under <c>/rest</c>, with and without <c>.view</c>, and does what every request
/// goes through: parameters, version, sign-in, the envelope and the errors.
/// </summary>
public static partial class SubsonicEndpoint
{
    private const string XmlContentType = "application/xml";
    private const string MediaXmlContentType = "text/xml";
    private const string InternalError = "Internal server error.";

    private static readonly string[] Verbs = [HttpMethods.Get, HttpMethods.Post];

    public static void MapSubsonic(
        this IEndpointRouteBuilder endpoints,
        string method,
        Func<SubsonicCall, Task<SubsonicPayload?>> handle) =>
        endpoints.Map(method, XmlContentType, async (context, format, parameters) =>
        {
            var call = await SignInAsync(context, parameters).ConfigureAwait(false);
            var payload = await handle(call).ConfigureAwait(false);
            await SucceedAsync(context, format, payload).ConfigureAwait(false);
        });

    /// <summary>A method that takes a body of its own, so only by POST.</summary>
    internal static void MapSubsonicBody(
        this IEndpointRouteBuilder endpoints,
        string method,
        Func<SubsonicCall, HttpRequest, Task<SubsonicPayload?>> handle) =>
        endpoints.Map(method, XmlContentType, [HttpMethods.Post], WriteFailureAsync(XmlContentType), async (context, format, parameters) =>
        {
            var call = await SignInAsync(context, parameters).ConfigureAwait(false);
            var payload = await handle(call, context.Request).ConfigureAwait(false);
            await SucceedAsync(context, format, payload).ConfigureAwait(false);
        });

    /// <summary>A method that answers with bytes and refuses with an HTTP status and a line of text.</summary>
    internal static void MapSubsonicStatusMedia(
        this IEndpointRouteBuilder endpoints,
        string method,
        Func<SubsonicCall, Task<IResult>> handle) =>
        endpoints.Map(method, MediaXmlContentType, Verbs, WriteStatusAsync, async (context, _, parameters) =>
        {
            // The client and version first: what sign-in refuses after them is all "not signed in",
            // credentials left out included.
            parameters.RequireText("c");
            ProtocolVersion.EnsureSupported(parameters.Require("v"));
            SubsonicCall call;
            try
            {
                call = await SignInAsync(context, parameters).ConfigureAwait(false);
            }
            catch (SubsonicException refusal)
            {
                await Results.Text(refusal.Message, statusCode: StatusCodes.Status401Unauthorized)
                    .ExecuteAsync(context)
                    .ConfigureAwait(false);
                return;
            }

            await SendAsync(context, await handle(call).ConfigureAwait(false)).ConfigureAwait(false);
        });

    /// <summary>
    /// A method that answers with bytes, not the envelope. It still refuses with the envelope, which
    /// in XML is then <c>text/xml</c>, as the spec asks of these methods.
    /// </summary>
    public static void MapSubsonicMedia(
        this IEndpointRouteBuilder endpoints,
        string method,
        Func<SubsonicCall, Task<IResult>> handle) =>
        endpoints.Map(method, MediaXmlContentType, async (context, _, parameters) =>
        {
            var call = await SignInAsync(context, parameters).ConfigureAwait(false);
            await SendAsync(context, await handle(call).ConfigureAwait(false)).ConfigureAwait(false);
        });

    /// <summary>
    /// A link the server made and signed itself: no sign-in, so <paramref name="handle"/> has to
    /// check the signature before anything else.
    /// </summary>
    internal static void MapSubsonicLink(
        this IEndpointRouteBuilder endpoints,
        string method,
        Func<SubsonicParameters, IServiceProvider, CancellationToken, Task<IResult>> handle) =>
        endpoints.Map(method, MediaXmlContentType, async (context, _, parameters) =>
        {
            var result = await handle(parameters, context.RequestServices, context.RequestAborted)
                .ConfigureAwait(false);
            await SendAsync(context, result).ConfigureAwait(false);
        });

    /// <summary>A method anybody may call, with no parameters required.</summary>
    public static void MapPublicSubsonic(
        this IEndpointRouteBuilder endpoints,
        string method,
        Func<SubsonicPayload?> handle) =>
        endpoints.Map(method, XmlContentType, (context, format, _) => SucceedAsync(context, format, handle()));

    private static async Task<SubsonicCall> SignInAsync(HttpContext context, SubsonicParameters parameters)
    {
        parameters.RequireText("c");
        ProtocolVersion.EnsureSupported(parameters.Require("v"));
        var authentication = context.RequestServices.GetRequiredService<SubsonicAuthentication>();
        var address = context.Connection.RemoteIpAddress?.ToString() ?? string.Empty;
        var account = await authentication
            .SignInAsync(parameters, address, context.RequestAborted)
            .ConfigureAwait(false);
        var request = context.Request;
        // The header as sent: request.Host throws on some hosts the server accepts, failing every method.
        var restAddress = $"{request.Scheme}://{request.Headers.Host}{request.PathBase.ToUriComponent()}/rest/";
        return new SubsonicCall(account, parameters, context.RequestServices, restAddress, context.RequestAborted);
    }

    private static Task SucceedAsync(HttpContext context, ResponseFormat format, SubsonicPayload? payload) =>
        ResponseWriter.WriteAsync(context, format, SubsonicResponse.Succeeded(payload), XmlContentType);

    // A tag can claim any type for a cover, so a browser is told not to guess another.
    private static Task SendAsync(HttpContext context, IResult result)
    {
        context.Response.Headers.XContentTypeOptions = "nosniff";
        IgnoreUnfitRange(context.Request.Headers, (result as FileStreamHttpResult)?.LastModified);
        return result.ExecuteAsync(context);
    }

    // ASP.NET cuts a range in any unit as if it were bytes. It also honours one beside an If-Range
    // later than the file's date, or beside text it cannot read, which would splice new bytes into a
    // stale copy: no entity tag is given out, so only the file's own date matches.
    private static void IgnoreUnfitRange(IHeaderDictionary headers, DateTimeOffset? changed)
    {
        var unit = headers.Range.ToString().Split('=')[0].Trim();
        var isBytes = unit.Equals("bytes", StringComparison.OrdinalIgnoreCase);

        // An HTTP date has whole seconds.
        var isCurrent = headers.IfRange.Count == 0
            || (HeaderUtilities.TryParseDate(headers.IfRange.ToString(), out var date)
                && date.ToUnixTimeSeconds() == changed?.ToUnixTimeSeconds());
        if (!isBytes || !isCurrent)
        {
            headers.Remove(HeaderNames.Range);
        }
    }

    private static void Map(
        this IEndpointRouteBuilder endpoints,
        string method,
        string xmlContentType,
        Func<HttpContext, ResponseFormat, SubsonicParameters, Task> handle) =>
        endpoints.Map(method, xmlContentType, Verbs, WriteFailureAsync(xmlContentType), handle);

    private static Func<HttpContext, ResponseFormat, SubsonicException, Task> WriteFailureAsync(string xmlContentType) =>
        (context, format, error) =>
            ResponseWriter.WriteAsync(context, format, SubsonicResponse.Failed(error), xmlContentType);

    private static Task WriteStatusAsync(HttpContext context, ResponseFormat format, SubsonicException error)
    {
        var status = error.Code switch
        {
            SubsonicErrorCode.NotFound => StatusCodes.Status404NotFound,
            SubsonicErrorCode.NotAuthorized => StatusCodes.Status403Forbidden,
            _ when error.Message == InternalError => StatusCodes.Status500InternalServerError,
            _ => StatusCodes.Status400BadRequest,
        };
        return Results.Text(error.Message, statusCode: status).ExecuteAsync(context);
    }

    private static void Map(
        this IEndpointRouteBuilder endpoints,
        string method,
        string xmlContentType,
        string[] verbs,
        Func<HttpContext, ResponseFormat, SubsonicException, Task> fail,
        Func<HttpContext, ResponseFormat, SubsonicParameters, Task> handle)
    {
        RequestDelegate respond = context => RespondAsync(context, fail, handle);
        var paths = method.Contains('.') ? [$"/rest/{method}"] : new[] { $"/rest/{method}", $"/rest/{method}.view" };
        foreach (var path in paths)
        {
            endpoints.MapMethods(path, verbs, respond).AllowAnonymous();
        }
    }

    private static async Task RespondAsync(
        HttpContext context,
        Func<HttpContext, ResponseFormat, SubsonicException, Task> fail,
        Func<HttpContext, ResponseFormat, SubsonicParameters, Task> handle)
    {
        // What an error is written as until the request has said otherwise.
        var format = ResponseFormat.Xml;
        try
        {
            format = ResponseFormat.ForErrors(SubsonicParameters.FromQuery(context.Request));
            var parameters = await SubsonicParameters.ReadAsync(context.Request).ConfigureAwait(false);
            format = ResponseFormat.ForErrors(parameters);
            format = ResponseFormat.From(parameters);

            await handle(context, format, parameters).ConfigureAwait(false);
        }
        catch (SubsonicException error)
        {
            await fail(context, format, error).ConfigureAwait(false);
        }
        catch (Exception exception) when (!context.RequestAborted.IsCancellationRequested
                                          && !context.Response.HasStarted)
        {
            var logger = context.RequestServices.GetRequiredService<ILoggerFactory>()
                .CreateLogger(typeof(SubsonicEndpoint).FullName!);
            LogFailure(logger, exception, context.Request.Path);
            var error = new SubsonicException(SubsonicErrorCode.Generic, InternalError);
            await fail(context, format, error).ConfigureAwait(false);
        }
    }

    // The path only: the query string carries credentials.
    [LoggerMessage(Level = LogLevel.Error, Message = "OpenSubsonic request to {Path} failed")]
    private static partial void LogFailure(ILogger logger, Exception exception, PathString path);
}
