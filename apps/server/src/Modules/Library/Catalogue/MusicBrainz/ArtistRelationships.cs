using Fonoteca.Sdk.MusicBrainz;

namespace Fonoteca.Library.Catalogue.MusicBrainz;

/// <param name="Id">The MusicBrainz id of the artist or label.</param>
/// <param name="Begin">Partial as stated; the screen shows the years.</param>
/// <param name="Qualifiers">What MusicBrainz says of the tie: <c>electric guitar</c>, <c>original</c>.</param>
public sealed record Relationship(string Name, string TargetKind, string Id, string? Begin, string? End, IReadOnlyList<string> Qualifiers);

public sealed record RelationshipGroup(string Label, IReadOnlyList<Relationship> Entries);

/// <summary>
/// An artist's ties to other artists and labels as lines of a biography page: a label (<c>Member of</c>) and the
/// people or labels under it. MusicBrainz's direction decides the wording, since a band's members and a
/// musician's bands are one relation read from either end.
/// </summary>
public static class ArtistRelationships
{
    private const string ArtistTarget = "Artist";
    private const string LabelTarget = "Label";

    private static readonly (string Type, string Direction, string Label)[] Wording =
    [
        ("member of band", "forward", "Member of"),
        ("member of band", "backward", "Members"),
        ("vocal", "forward", "Vocal support for"),
        ("vocal", "backward", "Vocals by"),
        ("founder", "forward", "Founded"),
        ("founder", "backward", "Founded by"),
        ("owner", "forward", "Owns"),
        ("owner", "backward", "Owned by"),
        ("publishing", "forward", "Publisher"),
        ("publishing", "backward", "Publishes"),
    ];

    public static IReadOnlyList<RelationshipGroup> Group(
        IEnumerable<MusicBrainzArtistRelation> artists,
        IEnumerable<MusicBrainzLabelRelation> labels)
    {
        var lines = artists
            .Select(relation => (relation.Type, relation.Direction, Line: new Relationship(
                relation.ArtistName, ArtistTarget, relation.ArtistId.ToString(), relation.Begin, relation.End, relation.Attributes ?? [])))
            .Concat(labels.Select(relation => (relation.Type, relation.Direction, Line: new Relationship(
                relation.LabelName, LabelTarget, relation.LabelId.ToString(), relation.Begin, relation.End, relation.Attributes ?? []))));
        return [.. lines
            .GroupBy(line => LabelOf(line.Type, line.Direction))
            .OrderBy(group => RankOf(group.Key))
            .ThenBy(group => group.Key, StringComparer.Ordinal)
            .Select(group => new RelationshipGroup(
                group.Key,
                [.. group.Select(line => line.Line)
                    .OrderBy(line => line.Begin ?? "9999", StringComparer.Ordinal)
                    .ThenBy(line => line.Name, StringComparer.Ordinal)]))];
    }

    private static string LabelOf(string type, string direction)
    {
        foreach (var (wordedType, wordedDirection, label) in Wording)
        {
            if (wordedType == type && wordedDirection == direction)
            {
                return label;
            }
        }

        return char.ToUpperInvariant(type[0]) + type[1..];
    }

    private static int RankOf(string label)
    {
        var rank = Array.FindIndex(Wording, worded => worded.Label == label);
        return rank >= 0 ? rank : Wording.Length;
    }
}
