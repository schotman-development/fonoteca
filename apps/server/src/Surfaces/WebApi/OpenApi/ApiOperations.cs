using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;

namespace Fonoteca.WebApi.OpenApi;

/// <summary>
/// Reads the operations off the mapped <c>/api</c> routes: a handler's parameter is a path parameter
/// where the route names it, else a query parameter where it is a plain value, else the body; what
/// the framework or the container supplies is not the client's. A response is described only where the
/// route says <c>Produces</c>.
/// </summary>
internal static partial class ApiOperations
{
    private const string ApiPrefix = "/api";

    private static readonly HashSet<string> Visitable = ["POST /api/session"];

    public static IReadOnlyList<ApiOperation> Of(EndpointDataSource routes) =>
        [.. routes.Endpoints.OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.RoutePattern.RawText?.StartsWith(ApiPrefix, StringComparison.Ordinal) == true)
            .SelectMany(Operations)];

    private static IEnumerable<ApiOperation> Operations(RouteEndpoint endpoint)
    {
        var handler = endpoint.Metadata.GetMetadata<MethodInfo>();
        var path = Constraint().Replace(endpoint.RoutePattern.RawText!, "{$1}").TrimEnd('/');
        var response = endpoint.Metadata.GetOrderedMetadata<IProducesResponseTypeMetadata>()
            .FirstOrDefault(produces => produces.StatusCode is >= 200 and < 300 && produces.Type is { } type && type != typeof(void))?.Type;
        var inPath = endpoint.RoutePattern.Parameters.Select(parameter => parameter.Name).ToHashSet(StringComparer.Ordinal);
        var methods = endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? [];
        foreach (var method in methods)
        {
            var parameters = new List<ApiParameter>();
            Type? body = null;
            foreach (var parameter in handler?.GetParameters() ?? [])
            {
                var type = parameter.ParameterType;
                if (inPath.Contains(parameter.Name!))
                {
                    parameters.Add(new(parameter.Name!, "path", type, true));
                }
                else if (IsPlainValue(type))
                {
                    parameters.Add(new(parameter.Name!, "query", type, !IsOptional(parameter)));
                }
                else if (IsFromBody(type))
                {
                    body = type;
                }
            }

            yield return new ApiOperation(method, path, parameters, body, response, !Visitable.Contains($"{method} {path}"));
        }
    }

    private static bool IsPlainValue(Type type)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        return type.IsPrimitive || type.IsEnum || type == typeof(string) || type == typeof(Guid) || type == typeof(decimal) || type == typeof(DateTimeOffset);
    }

    // The handlers' request records are nested in their endpoints class; every service is an interface.
    private static bool IsFromBody(Type type) => type is { IsNested: true, IsSealed: true, IsClass: true };

    private static bool IsOptional(ParameterInfo parameter) =>
        parameter.HasDefaultValue || Nullable.GetUnderlyingType(parameter.ParameterType) is not null
        || new NullabilityInfoContext().Create(parameter).ReadState == NullabilityState.Nullable;

    [GeneratedRegex(@"\{(\w+)(?:[:?][^}]*)?\}")]
    private static partial Regex Constraint();
}
