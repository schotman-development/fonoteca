using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Fonoteca.Kernel.Jobs;
using Fonoteca.WebApi.OpenApi;

namespace Fonoteca.WebApi.Tests;

public sealed class OpenApiTests(Postgres postgres)
{
    internal sealed record Node(string Name, Node? Next, IReadOnlyList<Node> Children, JobState? State, int? Count, Dictionary<string, long> Totals);

    private static JsonObject Build(ApiOperation operation) => OpenApiDocument.Build([operation]);

    [Fact]
    public async Task TheDocumentIsServedAtTheOpenApiPathToAVisitorAndNamesEveryMappedRoute()
    {
        await using var api = await WebApiUnderTest.StartAsync(postgres);

        var response = await api.OpenBrowser().GetAsync("/openapi/v1.json");
        var paths = (await Browser.ReadAsync(response)).GetProperty("paths");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType!.MediaType);
        foreach (var path in new[] { "/api/passes", "/api/passes/flow", "/api/activity", "/api/activity/{id}/undo", "/api/needs-you", "/api/needs-you/count", "/api/system", "/api/media/songs/{id}/stream", "/api/media/covers/{id}", "/api/session", "/api/downloads/{id}", "/api/library/scan" })
        {
            Assert.True(paths.TryGetProperty(path, out _), path);
        }

        Assert.Equal("id", paths.GetProperty("/api/downloads/{id}").GetProperty("get").GetProperty("parameters")[0].GetProperty("name").GetString());
    }

    [Fact]
    public async Task OnlyTheSignInRouteNeedsNoSession()
    {
        await using var api = await WebApiUnderTest.StartAsync(postgres);

        var paths = (await Browser.ReadAsync(await api.OpenBrowser().GetAsync("/openapi/v1.json"))).GetProperty("paths");

        Assert.False(paths.GetProperty("/api/session").GetProperty("post").TryGetProperty("security", out _));
        Assert.True(paths.GetProperty("/api/passes").GetProperty("get").TryGetProperty("security", out _));
    }

    [Fact]
    public async Task ARouteThatSaysWhatItProducesDescribesItsResponse()
    {
        await using var api = await WebApiUnderTest.StartAsync(postgres);

        var document = await Browser.ReadAsync(await api.OpenBrowser().GetAsync("/openapi/v1.json"));

        var schema = document.GetProperty("paths").GetProperty("/api/passes").GetProperty("get")
            .GetProperty("responses").GetProperty("200").GetProperty("content").GetProperty("application/json").GetProperty("schema");
        Assert.Equal("#/components/schemas/FlowStatus", schema.GetProperty("$ref").GetString());
        Assert.True(document.GetProperty("components").GetProperty("schemas").TryGetProperty("PassStatus", out _));
    }

    [Theory]
    [InlineData("GET", "/api/passes", "getPasses")]
    [InlineData("GET", "/api/needs-you/count", "getNeedsYouCount")]
    [InlineData("GET", "/api/media/songs/{id}/stream", "getMediaSongsByIdStream")]
    [InlineData("POST", "/api/downloads/{id}/answer", "postDownloadsByIdAnswer")]
    public void AnOperationIsNamedByItsMethodAndPath(string method, string path, string expected) =>
        Assert.Equal(expected, OpenApiDocument.OperationId(method, path));

    [Fact]
    public void ASelfReferringTypeEndsAndAnOptionalPropertyIsNotRequired()
    {
        var schema = Build(new("GET", "/api/x", [], null, typeof(Node), true))["components"]!["schemas"]!["OpenApiTestsNode"]!;

        var required = schema["required"]!.AsArray().Select(name => name!.GetValue<string>()).ToList();
        Assert.Contains("name", required);
        Assert.DoesNotContain("next", required);
        Assert.Contains("children", required);
        Assert.Equal("array", schema["properties"]!["children"]!["type"]!.GetValue<string>());
        Assert.Equal("#/components/schemas/OpenApiTestsNode", schema["properties"]!["children"]!["items"]!["$ref"]!.GetValue<string>());
        Assert.Equal("integer", schema["properties"]!["totals"]!["additionalProperties"]!["type"]!.GetValue<string>());
    }

    [Fact]
    public void AnEnumIsItsNamesOnlyWhereTheWireWritesNames()
    {
        var generator = new SchemaGenerator();

        var named = generator.For(typeof(JobState));
        var numbered = generator.For(typeof(DayOfWeek));

        Assert.Equal("string", named["type"]!.GetValue<string>());
        Assert.Equal("Running", named["enum"]![1]!.GetValue<string>());
        Assert.Equal("integer", numbered["type"]!.GetValue<string>());
    }

    [Fact]
    public void ParametersAndABodyAreDescribed()
    {
        var document = Build(new(
            "POST",
            "/api/x/{id}",
            [new("id", "path", typeof(Guid), true), new("size", "query", typeof(int?), false)],
            typeof(Node),
            null,
            true));

        var operation = document["paths"]!["/api/x/{id}"]!["post"]!;
        Assert.Equal("uuid", operation["parameters"]![0]!["schema"]!["format"]!.GetValue<string>());
        Assert.False(operation["parameters"]![1]!["required"]!.GetValue<bool>());
        Assert.Equal(["integer", "null"], operation["parameters"]![1]!["schema"]!["type"]!.AsArray().Select(kind => kind!.GetValue<string>()));
        Assert.NotNull(operation["requestBody"]!["content"]!["application/json"]!["schema"]);
        Assert.Equal(JsonValueKind.Object, JsonDocument.Parse(document.ToJsonString()).RootElement.ValueKind);
    }
}
