using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Http;

namespace Fonoteca.OpenSubsonic.Protocol;

/// <summary>Sends an envelope. A failure is still HTTP 200: the protocol reports it in the body.</summary>
public static class ResponseWriter
{
    public static Task WriteAsync(
        HttpContext context,
        ResponseFormat format,
        JsonObject response,
        string xmlContentType)
    {
        var (contentType, body) = format.Encoding switch
        {
            ResponseEncoding.Json => ("application/json", Json(response)),
            ResponseEncoding.Jsonp => ("application/javascript", $"{format.Callback}({Json(response)});"),
            _ => (xmlContentType, XmlEncoding.Encode(response)),
        };

        context.Response.ContentType = $"{contentType}; charset=utf-8";
        return context.Response.WriteAsync(body, context.RequestAborted);
    }

    private static string Json(JsonObject response) =>
        new JsonObject { [SubsonicResponse.RootName] = response.DeepClone() }.ToJsonString();
}
