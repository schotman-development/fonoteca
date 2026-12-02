using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Fonoteca.OpenSubsonic.Browsing;
using Fonoteca.OpenSubsonic.Lists;
using Fonoteca.OpenSubsonic.Lyrics;
using Fonoteca.OpenSubsonic.Media;
using Fonoteca.OpenSubsonic.Playlists;
using Fonoteca.OpenSubsonic.PlayQueues;
using Fonoteca.OpenSubsonic.Protocol;
using Fonoteca.OpenSubsonic.Radio;
using Fonoteca.OpenSubsonic.Scanning;
using Fonoteca.OpenSubsonic.Searching;
using Fonoteca.OpenSubsonic.Similarity;
using Fonoteca.OpenSubsonic.SystemInfo;
using Fonoteca.OpenSubsonic.Transcoding;
using Fonoteca.OpenSubsonic.Users;

namespace Fonoteca.OpenSubsonic.Tests;

/// <summary>
/// The spec's own example responses, read into the payload types and written back unchanged: a
/// field a type lacks or misnames fails here. The files are copied from the OpenSubsonic spec
/// (commit dfbfccf) and repaired where broken: invalid JSON, numbers and booleans written as
/// strings, a list written as one object, a time without a zone, a required field missing. A few
/// examples also carry fields that neither the spec's tables nor Navidrome give the object; those
/// are listed and left out.
/// </summary>
public class SpecExampleTests
{
    private static readonly Dictionary<string, Type> Types = new()
    {
        ["album"] = typeof(AlbumID3WithSongs),
        ["albumInfo"] = typeof(AlbumInfo),
        ["albumList"] = typeof(AlbumList),
        ["albumList2"] = typeof(AlbumList2),
        ["artist"] = typeof(ArtistWithAlbumsID3),
        ["artistInfo"] = typeof(ArtistInfo),
        ["artistInfo2"] = typeof(ArtistInfo2),
        ["artists"] = typeof(ArtistsID3),
        ["directory"] = typeof(MusicDirectory),
        ["genres"] = typeof(Genres),
        ["indexes"] = typeof(Indexes),
        ["internetRadioStations"] = typeof(InternetRadioStations),
        ["license"] = typeof(License),
        ["lyrics"] = typeof(PlainLyrics),
        ["lyricsList"] = typeof(LyricsList),
        ["musicFolders"] = typeof(MusicFolders),
        ["nowPlaying"] = typeof(NowPlaying),
        ["openSubsonicExtensions"] = typeof(OpenSubsonicExtension[]),
        ["playQueue"] = typeof(PlayQueue),
        ["playQueueByIndex"] = typeof(PlayQueueByIndex),
        ["playlist"] = typeof(PlaylistWithSongs),
        ["playlists"] = typeof(PlaylistList),
        ["randomSongs"] = typeof(Songs),
        ["scanStatus"] = typeof(ScanStatus),
        ["searchResult2"] = typeof(SearchResult2),
        ["searchResult3"] = typeof(SearchResult3),
        ["similarSongs"] = typeof(Songs),
        ["similarSongs2"] = typeof(Songs),
        ["song"] = typeof(Child),
        ["songsByGenre"] = typeof(Songs),
        ["sonicMatch"] = typeof(SonicMatch[]),
        ["starred"] = typeof(Starred),
        ["starred2"] = typeof(Starred2),
        ["tokenInfo"] = typeof(TokenInfo),
        ["topSongs"] = typeof(Songs),
        ["transcodeDecision"] = typeof(TranscodeDecision),
        ["user"] = typeof(User),
        ["users"] = typeof(UserList),
    };

    // File, the member of the payload that holds the objects ("" for the payload itself), the fields.
    private static readonly (string File, string Member, string[] Fields)[] Strays =
    [
        ("getalbum.json", "", ["parent", "album", "title", "isDir"]),
        ("getalbumlist2.json", "album", ["album", "title"]),
        ("getartist.json", "album", ["parent", "album", "title", "isDir"]),
        ("search2.json", "artist", ["albumCount"]),
    ];

    private static readonly JsonSerializerOptions Strict = new(SubsonicResponse.SerializerOptions)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    public static TheoryData<string> Examples() =>
        new(Directory.GetFiles(Folder, "*.json").Select(path => Path.GetFileName(path)).Order());

    private static string Folder => Path.Combine(AppContext.BaseDirectory, "SpecExamples");

    [Theory]
    [MemberData(nameof(Examples))]
    public void An_example_survives_the_payload_type(string file)
    {
        var (name, example) = Read(file);

        var payload = example.Deserialize(Types[name], Strict)!;
        var written = SubsonicResponse.Succeeded(new(name, payload))[name]!;

        Assert.Equal(Canonical(example), Canonical(written));
    }

    [Theory]
    [MemberData(nameof(Examples))]
    public void An_example_is_writable_as_xml(string file)
    {
        var (name, example) = Read(file);
        var payload = example.Deserialize(Types[name], Strict)!;

        var xml = XmlEncoding.Encode(SubsonicResponse.Succeeded(new(name, payload)));

        Assert.NotEmpty(XDocument.Parse(xml).Root!.Elements());
    }

    private static (string Name, JsonNode Example) Read(string file)
    {
        var (name, example) = JsonNode.Parse(File.ReadAllText(Path.Combine(Folder, file)))!.AsObject().Single();
        foreach (var stray in Strays.Where(stray => stray.File == file))
        {
            var node = stray.Member.Length == 0 ? example! : example![stray.Member]!;
            var objects = node is JsonArray items ? items.Select(item => item!.AsObject()) : [node.AsObject()];
            foreach (var item in objects)
            {
                foreach (var field in stray.Fields)
                {
                    item.Remove(field);
                }
            }
        }

        return (name, example!);
    }

    // Member order carries no meaning, and one instant has several spellings.
    private static string Canonical(JsonNode node) => node switch
    {
        JsonObject members => "{" + string.Join(",", members
            .OrderBy(member => member.Key, StringComparer.Ordinal)
            .Select(member => $"{member.Key}:{Canonical(member.Value!)}")) + "}",
        JsonArray items => "[" + string.Join(",", items.Select(item => Canonical(item!))) + "]",
        _ when node.GetValueKind() == JsonValueKind.Number =>
            node.GetValue<double>().ToString(CultureInfo.InvariantCulture),
        _ when node.GetValueKind() == JsonValueKind.String && Instant(node.GetValue<string>()) is { } instant =>
            instant.ToUniversalTime().ToString("O"),
        _ => node.ToJsonString(),
    };

    // Some examples state nanoseconds, finer than a .NET instant holds.
    private static DateTimeOffset? Instant(string text)
    {
        var trimmed = Regex.Replace(text, @"(\.\d{7})\d+", "$1");
        return Regex.IsMatch(trimmed, @"^\d{4}-\d\d-\d\dT")
            && DateTimeOffset.TryParse(trimmed, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var instant)
                ? instant
                : null;
    }
}
