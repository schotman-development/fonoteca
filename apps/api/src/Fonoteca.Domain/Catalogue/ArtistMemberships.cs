using System.Text.Json;
using Fonoteca.Domain.Abstractions;

namespace Fonoteca.Domain.Catalogue;

/// <summary>
/// The memberships stored on an artist, and the order a page lists them in.
/// </summary>
public static class ArtistMemberships
{
    /// <summary>A week, as every lookup that found nothing: a source gains answers over time.</summary>
    public static readonly TimeSpan NothingFoundRetryAfter = TimeSpan.FromDays(7);

    public static string Write(IReadOnlyList<MusicBrainzMembership> memberships)
    {
        ArgumentNullException.ThrowIfNull(memberships);

        return JsonSerializer.Serialize(memberships.Select(membership => new Entry(
            membership.Other.Value,
            membership.Name,
            membership.OtherIsGroup,
            membership.BeganYear,
            membership.EndedYear,
            membership.Roles)));
    }

    /// <summary>Oldest first, then by name, so a page prints a line-up in the order it formed.</summary>
    public static IReadOnlyList<Entry> Read(string? json) =>
        string.IsNullOrEmpty(json)
            ? []
            : [.. (JsonSerializer.Deserialize<List<Entry>>(json) ?? [])
                .OrderBy(entry => entry.BeganYear ?? int.MaxValue)
                .ThenBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)];

    /// <summary>Whether an earlier lookup is still believed: an answer for good, "none" for a week.</summary>
    public static bool IsFresh(DateTimeOffset? asked, bool foundAny, DateTimeOffset now) =>
        asked is { } at && (foundAny || now - at < NothingFoundRetryAfter);

    /// <summary>MusicBrainz's artist type as the wire names it: person, group, or other.</summary>
    public static string TypeOf(string? musicBrainzType) =>
        musicBrainzType is null ? "other"
        : musicBrainzType.Equals("Person", StringComparison.OrdinalIgnoreCase) ? "person"
        : musicBrainzType.Equals("Group", StringComparison.OrdinalIgnoreCase) ? "group"
        : "other";

    public sealed record Entry(
        Guid Other,
        string Name,
        bool OtherIsGroup,
        int? BeganYear,
        int? EndedYear,
        IReadOnlyList<string> Roles);
}
