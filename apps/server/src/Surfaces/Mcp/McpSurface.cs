using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;

namespace Fonoteca.Mcp;

/// <summary>
/// <c>POST /mcp</c>: the Model Context Protocol's JSON-RPC over plain HTTP, stateless, answering
/// <c>initialize</c>, <c>tools/list</c> and <c>tools/call</c>. <c>Mcp:Token</c> empty is a 404, read per
/// request. The host registers <see cref="Fonoteca.Acquisition.Follow.IFollows"/> and <see cref="Fonoteca.Acquisition.Wanted.IWanted"/>.
/// </summary>
public static class McpSurface
{
    private const string ProtocolVersion = "2025-03-26";
    private const int MethodNotFound = -32601;
    private const int InvalidParams = -32602;

    public static IEndpointRouteBuilder MapMcp(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/mcp", HandleAsync).AllowAnonymous();
        return endpoints;
    }

    private static async Task<IResult> HandleAsync(HttpContext context, IConfiguration configuration)
    {
        var token = configuration["Mcp:Token"];
        if (string.IsNullOrEmpty(token))
        {
            return Results.NotFound();
        }

        if (context.Request.Headers.Authorization != $"Bearer {token}")
        {
            return Results.Unauthorized();
        }

        JsonNode? request;
        try
        {
            request = await JsonNode.ParseAsync(context.Request.Body, cancellationToken: context.RequestAborted).ConfigureAwait(false);
        }
        catch (JsonException)
        {
            return Results.BadRequest();
        }

        if (request is not JsonObject message || message["method"]?.GetValue<string>() is not { } method)
        {
            return Results.BadRequest();
        }

        // A notification has no id and is answered with nothing.
        if (message["id"] is not { } id)
        {
            return Results.Accepted();
        }

        var answer = method switch
        {
            "initialize" => Result(id, new JsonObject
            {
                ["protocolVersion"] = ProtocolVersion,
                ["capabilities"] = new JsonObject { ["tools"] = new JsonObject() },
                ["serverInfo"] = new JsonObject { ["name"] = "fonoteca", ["version"] = "1" },
            }),
            "tools/list" => Result(id, new JsonObject { ["tools"] = new JsonArray([.. FollowingTools.All.Select(Describe)]) }),
            "tools/call" => await CallAsync(id, message["params"], context).ConfigureAwait(false),
            _ => Failure(id, MethodNotFound, "No such method"),
        };
        return Results.Json(answer);
    }

    private static async Task<JsonObject> CallAsync(JsonNode id, JsonNode? parameters, HttpContext context)
    {
        var name = parameters?["name"]?.GetValue<string>();
        var tool = FollowingTools.All.FirstOrDefault(candidate => candidate.Name == name);
        if (tool is null)
        {
            return Failure(id, InvalidParams, "No such tool");
        }

        var arguments = parameters?["arguments"]?.Deserialize<JsonElement>() ?? default;
        var call = new ToolCall(arguments, context.RequestAborted);
        var missing = tool.Required.Where(required => string.IsNullOrWhiteSpace(call.OptionalText(required))).ToList();
        if (missing.Count > 0)
        {
            return Failure(id, InvalidParams, $"Needed: {string.Join(", ", missing)}");
        }

        var result = await tool.Run(call, context.RequestServices).ConfigureAwait(false);
        return Result(id, new JsonObject
        {
            ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = FollowingTools.ToText(result) }),
        });
    }

    private static JsonObject Describe(Tool tool) => new()
    {
        ["name"] = tool.Name,
        ["description"] = tool.Description,
        ["inputSchema"] = new JsonObject
        {
            ["type"] = "object",
            ["required"] = new JsonArray([.. tool.Required.Select(required => (JsonNode)required)]),
        },
    };

    private static JsonObject Result(JsonNode id, JsonNode result) => new() { ["jsonrpc"] = "2.0", ["id"] = id.DeepClone(), ["result"] = result };

    private static JsonObject Failure(JsonNode id, int code, string message) =>
        new() { ["jsonrpc"] = "2.0", ["id"] = id.DeepClone(), ["error"] = new JsonObject { ["code"] = code, ["message"] = message } };
}
