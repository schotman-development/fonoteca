using System.Text.Json.Nodes;
using System.Xml.Linq;

namespace Fonoteca.OpenSubsonic.Protocol;

/// <summary>
/// The XML form of a response, by the protocol's convention: a single value is an attribute, an
/// object is a child element, and a list is its element repeated.
/// </summary>
public static class XmlEncoding
{
    private static readonly XNamespace Namespace = "http://subsonic.org/restapi";

    public static string Encode(JsonObject response) =>
        """<?xml version="1.0" encoding="UTF-8"?>"""
        + Element(SubsonicResponse.RootName, response).ToString(SaveOptions.DisableFormatting);

    private static XElement Element(string name, JsonNode node)
    {
        var element = new XElement(Namespace + name);
        if (node is not JsonObject members)
        {
            element.Value = node.ToString();
            return element;
        }

        foreach (var (key, value) in members)
        {
            switch (value)
            {
                case JsonArray items:
                    element.Add(items.Select(item => Element(key, item!)));
                    break;
                case JsonObject child:
                    element.Add(Element(key, child));
                    break;
                case JsonValue scalar:
                    element.SetAttributeValue(key, scalar.ToString());
                    break;
            }
        }

        return element;
    }
}
