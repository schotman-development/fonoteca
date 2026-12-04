using System.Text;
using System.Text.Json.Nodes;
using System.Xml;
using System.Xml.Linq;

namespace Fonoteca.OpenSubsonic.Protocol;

/// <summary>
/// The XML form of a response, by the protocol's convention: a single value is an attribute, an
/// object is a child element, and a list is its element repeated. The elements the protocol writes
/// differently are listed here by name.
/// </summary>
public static class XmlEncoding
{
    private static readonly XNamespace Namespace = "http://subsonic.org/restapi";

    // Elements whose "value" is the element's own text.
    private static readonly string[] TextElements = ["genre", "lyrics", "line", "cue"];

    // Elements that write their single values as child elements, not attributes.
    private static readonly string[] ElementsOfElements = ["albumInfo", "artistInfo", "artistInfo2"];

    // A carriage return written as itself is read back as a line feed, or not at all.
    private static readonly XmlWriterSettings Writing =
        new() { OmitXmlDeclaration = true, NewLineHandling = NewLineHandling.Entitize };

    public static string Encode(JsonObject response)
    {
        var xml = new StringBuilder("""<?xml version="1.0" encoding="UTF-8"?>""");
        using (var writer = XmlWriter.Create(xml, Writing))
        {
            Element(SubsonicResponse.RootName, response).WriteTo(writer);
        }

        return xml.ToString();
    }

    private static XElement Element(string name, JsonNode node)
    {
        var element = new XElement(Namespace + name);
        if (node is not JsonObject members)
        {
            element.Value = Text(node);
            return element;
        }

        foreach (var (key, value) in members)
        {
            switch (value)
            {
                case JsonArray items:
                    // JSON calls the list "agents"; each of its XML elements is an "agent".
                    var itemName = key == "agents" ? "agent" : key;
                    element.Add(items.Select(item => Element(itemName, item!)));
                    break;
                case JsonObject child:
                    element.Add(Element(key, child));
                    break;
                case JsonValue scalar when key == "value" && TextElements.Contains(name):
                    element.Add(new XText(Text(scalar)));
                    break;
                case JsonValue scalar when IsChildElement(name, key):
                    element.Add(Element(key, scalar));
                    break;
                case JsonValue scalar:
                    element.SetAttributeValue(key, Text(scalar));
                    break;
            }
        }

        return element;
    }

    private static bool IsChildElement(string element, string member) =>
        ElementsOfElements.Contains(element) || (element == "sonicMatch" && member == "similarity");

    private static string Text(JsonNode value) => Writable(value.ToString());

    // XML 1.0 has no way to write most control characters, and a tag can hold any of them.
    internal static string Writable(string text)
    {
        if (text.All(XmlConvert.IsXmlChar))
        {
            return text;
        }

        // Rune enumeration keeps surrogate pairs whole and turns a lone half into U+FFFD.
        var legal = new StringBuilder(text.Length);
        foreach (var rune in text.EnumerateRunes())
        {
            if (!rune.IsBmp || XmlConvert.IsXmlChar((char)rune.Value))
            {
                legal.Append(rune.ToString());
            }
        }

        return legal.ToString();
    }
}
