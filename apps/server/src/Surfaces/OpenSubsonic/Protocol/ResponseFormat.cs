using System.Text.RegularExpressions;

namespace Fonoteca.OpenSubsonic.Protocol;

public enum ResponseEncoding
{
    Xml,
    Json,
    Jsonp,
}

/// <summary>What the <c>f</c> and <c>callback</c> parameters ask for.</summary>
public sealed partial record ResponseFormat(ResponseEncoding Encoding, string? Callback = null)
{
    public static readonly ResponseFormat Xml = new(ResponseEncoding.Xml);
    public static readonly ResponseFormat Json = new(ResponseEncoding.Json);

    public static ResponseFormat From(SubsonicParameters parameters) =>
        parameters.Find("f") switch
        {
            "json" => Json,
            "jsonp" => Jsonp(parameters.Require("callback")),
            _ => Xml,
        };

    /// <summary>What a refusal is written in while the callback is not yet known to be usable.</summary>
    public static ResponseFormat ForErrors(SubsonicParameters parameters) =>
        parameters.Find("f") is "json" or "jsonp" ? Json : Xml;

    // The callback is written into a script verbatim, so it has to be a plain identifier.
    private static ResponseFormat Jsonp(string callback) =>
        Identifier().IsMatch(callback)
            ? new ResponseFormat(ResponseEncoding.Jsonp, callback)
            : throw new SubsonicException(SubsonicErrorCode.Generic, "Invalid callback parameter.");

    [GeneratedRegex(@"\A[a-zA-Z_$][a-zA-Z0-9_$]*\z")]
    private static partial Regex Identifier();
}
