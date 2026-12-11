using Fonoteca.Sdk.MusicBrainz;

namespace Fonoteca.Library.Catalogue.MusicBrainz;

/// <param name="TrackCount">What MusicBrainz says the edition has; null where it was not asked.</param>
/// <param name="HeldCount">The songs the library holds of the album.</param>
public sealed record Edition(
    string? ReleaseId,
    string? Date,
    int? Year,
    IReadOnlyList<string> Labels,
    string? Country,
    string? Barcode,
    string? Status,
    string? Medium,
    int? TrackCount,
    int HeldCount,
    bool IsHeld);

/// <summary>
/// The editions of an album. Only the held one is known: MusicBrainz's other releases of the release group
/// are not asked for yet, which <see cref="OtherEditionsKnown"/> says outright rather than showing a list that
/// looks whole.
/// </summary>
public sealed record EditionsAnswer(MusicBrainzState State, IReadOnlyList<Edition> Editions, bool OtherEditionsKnown);

/// <summary>A release's media as a person writes them: <c>CD</c>, <c>2 × CD</c>, <c>CD, DVD-Video</c>.</summary>
public static class MediumText
{
    public static string? Of(IReadOnlyList<MusicBrainzMedium> media)
    {
        var formats = media
            .GroupBy(medium => string.IsNullOrWhiteSpace(medium.Format) ? "Medium" : medium.Format)
            .Select(group => group.Count() == 1 ? group.Key : $"{group.Count()} × {group.Key}")
            .ToList();
        return formats.Count == 0 ? null : string.Join(", ", formats);
    }
}
