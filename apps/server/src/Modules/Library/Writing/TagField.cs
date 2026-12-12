using System.Text.Json.Serialization;

namespace Fonoteca.Library.Writing;

/// <summary>The tags a person or a filing may set. Each is one that ATL writes in every container the library holds.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum TagField
{
    Title,
    Artist,
    Album,
    AlbumArtist,
    Composer,
    Genre,

    /// <summary>A year or a whole date: ATL cannot tell "2022" from "2022-01-01", so the two are one value, shown as the year.</summary>
    Date,
    Track,
    Disc,
    TitleSort,
    ArtistSort,
    AlbumSort,
    AlbumArtistSort,
    Label,
    Comment,
    ReleaseId,
    RecordingId,

    /// <summary>"-6.23 dB": what brings the track to ReplayGain 2.0's reference loudness.</summary>
    ReplayGainTrackGain,

    /// <summary>The highest sample as a linear amplitude: "0.988553".</summary>
    ReplayGainTrackPeak,
}

/// <summary>
/// Values by field; a field with no values is a field the file does not carry. As an edit, a field named
/// is set to its values (none removes it) and a field left out is left alone.
/// </summary>
public sealed class TagSet
{
    public static readonly TagSet Empty = new(new Dictionary<TagField, IReadOnlyList<string>>());

    private readonly IReadOnlyDictionary<TagField, IReadOnlyList<string>> _fields;

    public TagSet(IReadOnlyDictionary<TagField, IReadOnlyList<string>> fields) => _fields = fields;

    public IEnumerable<TagField> Named => _fields.Keys;

    public bool IsNamed(TagField field) => _fields.ContainsKey(field);

    public IReadOnlyList<string> Get(TagField field) => _fields.GetValueOrDefault(field) ?? [];

    /// <summary>These fields with the other's laid over them: where both name a field, the other's wins.</summary>
    public TagSet Over(TagSet other) =>
        new(other.Named.ToDictionary(field => field, other.Get)
            .Concat(_fields.Where(each => !other.IsNamed(each.Key)))
            .ToDictionary(each => each.Key, each => each.Value));

    public TagSet With(TagField field, params string[] values) =>
        new(new Dictionary<TagField, IReadOnlyList<string>>(_fields) { [field] = values });
}
