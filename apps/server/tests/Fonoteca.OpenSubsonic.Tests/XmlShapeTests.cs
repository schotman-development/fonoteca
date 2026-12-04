using System.Xml.Linq;
using Fonoteca.OpenSubsonic.Browsing;
using Fonoteca.OpenSubsonic.Lyrics;
using Fonoteca.OpenSubsonic.Media;
using Fonoteca.OpenSubsonic.Protocol;
using Fonoteca.OpenSubsonic.Similarity;

namespace Fonoteca.OpenSubsonic.Tests;

/// <summary>Where the XML form is not what the JSON form would suggest.</summary>
public class XmlShapeTests
{
    private static readonly Child Song = new() { Id = "1", IsDir = false, Title = "One" };

    [Fact]
    public void A_genre_name_is_the_elements_text()
    {
        var genres = new Genres { Genre = [new() { Value = "Rock", SongCount = 2, AlbumCount = 1 }] };

        Assert.Equal(
            """<genres><genre songCount="2" albumCount="1">Rock</genre></genres>""",
            Xml("genres", genres));
    }

    [Fact]
    public void Plain_lyrics_are_the_elements_text()
    {
        var lyrics = new PlainLyrics { Value = "La", Artist = "A" };

        Assert.Equal("""<lyrics artist="A">La</lyrics>""", Xml("lyrics", lyrics));
    }

    [Fact]
    public void Timed_lyrics_name_each_agent_and_keep_a_cue_lines_value_as_an_attribute()
    {
        var lyrics = new StructuredLyrics
        {
            Lang = "eng",
            Synced = true,
            Line = [new() { Value = "You and I", Start = 1000 }],
            Agents = [new() { Id = "lead", Role = "main" }],
            CueLine =
            [
                new()
                {
                    Index = 0,
                    Value = "You",
                    Cue = [new() { Start = 1, ByteStart = 0, ByteEnd = 2, Value = "You" }],
                },
            ],
        };

        Assert.Equal(
            """<lyricsList><structuredLyrics lang="eng" synced="true">"""
            + """<line start="1000">You and I</line><agent id="lead" role="main" />"""
            + """<cueLine index="0" value="You"><cue start="1" byteStart="0" byteEnd="2">You</cue></cueLine>"""
            + "</structuredLyrics></lyricsList>",
            Xml("lyricsList", new LyricsList { StructuredLyrics = [lyrics] }));
    }

    [Theory]
    [InlineData("artistInfo")]
    [InlineData("artistInfo2")]
    [InlineData("albumInfo")]
    public void Information_is_written_as_child_elements(string name)
    {
        var info = new AlbumInfo { MusicBrainzId = "abc" };

        Assert.Equal($"<{name}><musicBrainzId>abc</musicBrainzId></{name}>", Xml(name, info));
    }

    [Fact]
    public void A_sonic_matchs_similarity_is_a_child_element()
    {
        SonicMatch[] matches = [new() { Entry = Song, Similarity = 0.5 }];

        Assert.Equal(
            """<sonicMatch><entry id="1" isDir="false" title="One" /><similarity>0.5</similarity></sonicMatch>""",
            Xml("sonicMatch", matches));
    }

    [Theory]
    [InlineData("a\u0000b\u0001c\u001Fd￿e", "abcde")]
    [InlineData("tab\there\nand \U0001F3B5", "tab\there\nand \U0001F3B5")]
    // U+10001 shares its low sixteen bits with an illegal character.
    [InlineData("\u0001\U00010001", "\U00010001")]
    public void Text_xml_cannot_hold_does_not_break_the_response(string title, string written)
    {
        var song = new Child { Id = "1", IsDir = false, Title = title, Isrc = [title] };

        var element = XElement.Parse(Xml("song", song), LoadOptions.PreserveWhitespace);

        Assert.Equal(written, element.Attribute("title")!.Value);
        Assert.Equal(written, element.Element("isrc")!.Value);
    }

    [Fact]
    public void Text_xml_cannot_hold_is_dropped_from_element_text_too()
    {
        var lyrics = new PlainLyrics { Value = "L\u0001a" };

        Assert.Equal("<lyrics>La</lyrics>", Xml("lyrics", lyrics));
    }

    [Fact]
    public void A_carriage_return_in_element_text_survives_being_read_back()
    {
        var lyrics = new PlainLyrics { Value = "L\r\na" };

        var read = XDocument.Parse(XmlEncoding.Encode(SubsonicResponse.Succeeded(new("lyrics", lyrics))));

        Assert.Equal("L\r\na", read.Root!.Elements().Single().Value);
    }

    // Not a theory row: an attribute cannot carry half a surrogate pair.
    [Fact]
    public void Half_a_surrogate_pair_is_replaced()
    {
        var title = "lone " + (char)0xD800 + " half";

        var element = XElement.Parse(Xml("song", new Child { Id = "1", IsDir = false, Title = title }));

        Assert.Equal("lone " + (char)0xFFFD + " half", element.Attribute("title")!.Value);
    }

    // The payload alone, without the envelope and its namespace.
    private static string Xml(string name, object payload)
    {
        var encoded = XmlEncoding.Encode(SubsonicResponse.Succeeded(new(name, payload)));
        var element = XDocument.Parse(encoded, LoadOptions.PreserveWhitespace).Root!.Elements().Single();
        foreach (var node in element.DescendantsAndSelf())
        {
            node.Name = node.Name.LocalName;
            node.Attributes().Where(attribute => attribute.IsNamespaceDeclaration).Remove();
        }

        return element.ToString(SaveOptions.DisableFormatting);
    }
}
