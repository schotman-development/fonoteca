using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Fonoteca.WebApi.OpenApi;

/// <summary>The document for the admin client's generator. It describes routes and says nothing of an account, so a visitor may read it.</summary>
internal static class OpenApiEndpoint
{
    public static void MapOpenApiEndpoint(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapGet("/openapi/v1.json", (EndpointDataSource routes) =>
            Results.Text(OpenApiDocument.Build(ApiOperations.Of(routes)).ToJsonString(), "application/json"));
}
