using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Fonoteca.OpenSubsonic.Protocol;

/// <summary>The one element a response carries, such as <c>license</c>.</summary>
public sealed record SubsonicPayload(string Name, object Value);

/// <summary>The <c>subsonic-response</c> envelope, as a tree both encodings are written from.</summary>
public static class SubsonicResponse
{
    public const string RootName = "subsonic-response";

    private static readonly string ServerVersion =
        typeof(SubsonicResponse).Assembly.GetName().Version!.ToString(3);

    /// <summary>How a payload object becomes JSON: camel case, and an unknown field left out.</summary>
    public static JsonSerializerOptions SerializerOptions { get; } = new(JsonSerializerOptions.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static JsonObject Succeeded(SubsonicPayload? payload)
    {
        var response = Envelope("ok");
        if (payload is not null)
        {
            response[payload.Name] = Serialize(payload.Value);
        }

        return response;
    }

    public static JsonObject Failed(SubsonicException error)
    {
        var response = Envelope("failed");
        response["error"] = Serialize(new { Code = (int)error.Code, error.Message });
        return response;
    }

    private static JsonObject Envelope(string status) =>
        new()
        {
            ["status"] = status,
            ["version"] = ProtocolVersion.Current,
            ["type"] = "fonoteca",
            ["serverVersion"] = ServerVersion,
            ["openSubsonic"] = true,
        };

    private static JsonNode? Serialize(object value) =>
        JsonSerializer.SerializeToNode(value, value.GetType(), SerializerOptions);
}
