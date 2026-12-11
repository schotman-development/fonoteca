using System.Text.Json.Serialization;

namespace Fonoteca.Library.Playlists;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum SmartValueKind
{
    Text,
    Number,

    /// <summary>A whole number of days.</summary>
    Days,

    /// <summary>One or more of the library's artists, by id.</summary>
    Artists,

    /// <summary>One or more of a fixed or listed set of words.</summary>
    Choices,
}

/// <param name="Group">Where a screen files it: song, people, album, artist or file.</param>
/// <param name="Choices">Filled for <see cref="SmartValueKind.Choices"/> by the library, from what it holds.</param>
public sealed record SmartField(
    string Id,
    string Group,
    string Label,
    SmartValueKind Kind,
    IReadOnlyList<string> Operators,
    IReadOnlyList<string> Choices);

/// <summary>What a rule can ask of a song, and with which operators. Pure: a rule is checked here before any query is made.</summary>
public static class SmartFields
{
    public const string Title = "title";
    public const string Genre = "genre";
    public const string Year = "year";
    public const string Added = "added";
    public const string Artist = "artist";
    public const string Album = "album";
    public const string ArtistName = "artistName";
    public const string Format = "format";
    public const string BitDepth = "bitDepth";
    public const string SamplingRate = "samplingRate";
    public const string BitRate = "bitRate";
    public const string Path = "path";

    private static readonly string[] TextOperators =
        [SmartOperators.Is, SmartOperators.IsNot, SmartOperators.Contains, SmartOperators.DoesNotContain];

    private static readonly string[] ListOperators = [SmartOperators.IsAnyOf, SmartOperators.IsNoneOf];

    private static readonly string[] NumberOperators =
        [SmartOperators.Is, SmartOperators.IsNot, SmartOperators.AtLeast, SmartOperators.AtMost];

    public static IReadOnlyList<SmartField> All { get; } =
    [
        new(Title, "song", "Title", SmartValueKind.Text, TextOperators, []),
        new(Genre, "song", "Genre", SmartValueKind.Choices, ListOperators, []),
        new(Year, "song", "Year", SmartValueKind.Number, NumberOperators, []),
        new(Added, "song", "Added", SmartValueKind.Days, [SmartOperators.InTheLast], []),
        new(Artist, "people", "Billed artist", SmartValueKind.Artists, ListOperators, []),
        new(Album, "album", "Album title", SmartValueKind.Text, TextOperators, []),
        new(ArtistName, "artist", "Artist name", SmartValueKind.Text, TextOperators, []),
        new(Format, "file", "Format", SmartValueKind.Choices, ListOperators, []),
        new(BitDepth, "file", "Bit depth", SmartValueKind.Number, NumberOperators, []),
        new(SamplingRate, "file", "Sample rate (Hz)", SmartValueKind.Number, NumberOperators, []),
        new(BitRate, "file", "Bit rate (kbit/s)", SmartValueKind.Number, NumberOperators, []),
        new(Path, "file", "Path", SmartValueKind.Text, TextOperators, []),
    ];
}
