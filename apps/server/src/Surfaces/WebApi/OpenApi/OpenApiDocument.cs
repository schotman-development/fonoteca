using System.Text.Json.Nodes;
using Fonoteca.WebApi.Session;

namespace Fonoteca.WebApi.OpenApi;

/// <summary>
/// The OpenAPI document of the routes, written by hand: the package that generates one is not in the
/// solution's pinned set. Pure, so it is tested without a server.
/// </summary>
internal static class OpenApiDocument
{
    private const string SessionScheme = "session";

    public static JsonObject Build(IEnumerable<ApiOperation> operations)
    {
        var schemas = new SchemaGenerator();
        var paths = new JsonObject();
        foreach (var operation in operations.OrderBy(each => each.Path, StringComparer.Ordinal).ThenBy(each => each.Method, StringComparer.Ordinal))
        {
            var item = paths[operation.Path] as JsonObject ?? (JsonObject)(paths[operation.Path] = new JsonObject());
            item[operation.Method.ToLowerInvariant()] = Describe(operation, schemas);
        }

        return new JsonObject
        {
            ["openapi"] = "3.1.0",
            ["info"] = new JsonObject { ["title"] = "Fonoteca", ["version"] = "1" },
            ["paths"] = paths,
            ["components"] = new JsonObject
            {
                ["schemas"] = schemas.Components,
                ["securitySchemes"] = new JsonObject
                {
                    [SessionScheme] = new JsonObject { ["type"] = "apiKey", ["in"] = "cookie", ["name"] = SessionCookie.Name },
                },
            },
        };
    }

    /// <summary>Unique by its method and path, so a generated client names it the same each build.</summary>
    internal static string OperationId(string method, string path)
    {
        var words = path.Split('/', StringSplitOptions.RemoveEmptyEntries)
            .Skip(1)
            .Select(segment => segment.StartsWith('{') ? "By" + Capitalised(segment.Trim('{', '}')) : Capitalised(segment));
        return method.ToLowerInvariant() + string.Concat(words.Select(word => string.Concat(word.Split('-').Select(Capitalised))));
    }

    private static string Capitalised(string word) => word.Length == 0 ? word : char.ToUpperInvariant(word[0]) + word[1..];

    private static JsonObject Describe(ApiOperation operation, SchemaGenerator schemas)
    {
        var described = new JsonObject
        {
            ["operationId"] = OperationId(operation.Method, operation.Path),
            ["tags"] = new JsonArray(operation.Path.Split('/', StringSplitOptions.RemoveEmptyEntries).ElementAtOrDefault(1) ?? "api"),
        };
        if (operation.Parameters.Count > 0)
        {
            described["parameters"] = new JsonArray([.. operation.Parameters.Select(parameter => (JsonNode)new JsonObject
            {
                ["name"] = parameter.Name,
                ["in"] = parameter.Location,
                ["required"] = parameter.IsRequired,
                ["schema"] = schemas.For(parameter.Type),
            })]);
        }

        if (operation.RequestBody is { } body)
        {
            described["requestBody"] = new JsonObject
            {
                ["required"] = true,
                ["content"] = new JsonObject { ["application/json"] = new JsonObject { ["schema"] = schemas.For(body) } },
            };
        }

        var success = new JsonObject { ["description"] = "Success" };
        if (operation.Response is { } response)
        {
            success["content"] = new JsonObject { ["application/json"] = new JsonObject { ["schema"] = schemas.For(response) } };
        }

        described["responses"] = new JsonObject { ["200"] = success };
        if (operation.NeedsSession)
        {
            described["security"] = new JsonArray(new JsonObject { [SessionScheme] = new JsonArray() });
        }

        return described;
    }
}
