using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using Fonoteca.OpenSubsonic.Protocol;

namespace Fonoteca.OpenSubsonic.Tests;

/// <summary>
/// Every payload type against the spec's schema for it: the same field names and the same required
/// ones, including the fields no example carries. The schemas are copied from the OpenSubsonic spec
/// (commit dfbfccf).
/// </summary>
public class SpecSchemaTests
{
    private static readonly Dictionary<string, string> Renamed = new()
    {
        ["FolderIndex"] = "Index",
        ["LyricAgent"] = "Agent",
        ["LyricCue"] = "Cue",
        ["LyricLine"] = "Line",
        ["MusicDirectory"] = "Directory",
        ["PlainLyrics"] = "Lyrics",
        ["PlaylistList"] = "Playlists",
        ["UserList"] = "Users",
    };

    // Fields Navidrome sends, and the spec's examples show, that the schema does not list.
    private static readonly Dictionary<string, string[]> Added = new()
    {
        ["AlbumID3"] = ["averageRating"],
        ["AlbumID3WithSongs"] = ["averageRating"],
        ["Artist"] = ["coverArt"],
        ["ArtistID3"] = ["userRating", "averageRating"],
        ["ArtistWithAlbumsID3"] = ["userRating", "averageRating"],
        ["Child"] = ["name", "songCount"],
        ["NowPlayingEntry"] = ["name", "songCount"],
        ["User"] = ["email"],
    };

    // The schema allows songs on a bare album; only AlbumID3WithSongs carries them here.
    private static readonly Dictionary<string, string> LeftOut = new() { ["AlbumID3"] = "song" };

    public static TheoryData<Type> PayloadTypes() =>
        new(typeof(SubsonicResponse).Assembly.GetExportedTypes()
            .Where(type => type.Namespace is not "Fonoteca.OpenSubsonic" and not "Fonoteca.OpenSubsonic.Protocol"
                and not "Fonoteca.OpenSubsonic.Authentication")
            .Where(type => type is { IsClass: true } and not { IsAbstract: true, IsSealed: true }));

    [Theory]
    [MemberData(nameof(PayloadTypes))]
    public void A_payload_type_has_the_schemas_fields(Type type)
    {
        var (fields, required) = Schema(Renamed.GetValueOrDefault(type.Name, type.Name));
        fields.UnionWith(Added.GetValueOrDefault(type.Name, []));
        if (LeftOut.TryGetValue(type.Name, out var leftOut))
        {
            fields.Remove(leftOut);
        }

        var properties = type.GetProperties();

        Assert.Equal(fields.Order(StringComparer.Ordinal), Names(properties));
        // A positional record's parameters are required by its constructor, without the attribute.
        if (type.GetConstructor(Type.EmptyTypes) is not null)
        {
            Assert.Equal(
                required.Order(StringComparer.Ordinal),
                Names(properties.Where(property => property.IsDefined(typeof(RequiredMemberAttribute)))));
        }
    }

    private static IEnumerable<string> Names(IEnumerable<PropertyInfo> properties) => properties
        .Select(property => JsonNamingPolicy.CamelCase.ConvertName(property.Name))
        .Order(StringComparer.Ordinal);

    private static (HashSet<string> Fields, HashSet<string> Required) Schema(string name) =>
        Read(JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "SpecSchemas", $"{name}.json")))!);

    // A schema is its own properties plus, under allOf, those of the schemas it extends.
    private static (HashSet<string> Fields, HashSet<string> Required) Read(JsonNode schema)
    {
        if (schema["$ref"] is { } reference)
        {
            return Schema(Path.GetFileNameWithoutExtension(reference.GetValue<string>()));
        }

        HashSet<string> fields = [.. schema["properties"]?.AsObject().Select(member => member.Key) ?? []];
        HashSet<string> required = [.. schema["required"]?.AsArray().Select(item => item!.GetValue<string>()) ?? []];
        foreach (var part in schema["allOf"]?.AsArray() ?? [])
        {
            var (partFields, partRequired) = Read(part!);
            fields.UnionWith(partFields);
            required.UnionWith(partRequired);
        }

        return (fields, required);
    }
}
