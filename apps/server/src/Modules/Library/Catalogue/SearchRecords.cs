using System.Text.Json.Serialization;
using Fonoteca.Library.Browsing;

namespace Fonoteca.Library.Catalogue;

/// <summary>In the order they rank among equals: artists and albums, then songs, then works.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum SearchKind
{
    Artist,
    Album,
    Song,
    Work,
}

/// <param name="Kinds">Null for every kind.</param>
public sealed record FindQuery(string Text, IReadOnlyCollection<SearchKind>? Kinds, int Offset, int Count, MusicScope Scope);

/// <summary>
/// One result of a kind. <see cref="Id"/> opens an artist, an album or a song (a cover is served under it too)
/// and is null for a work, which has no page of its own yet. <see cref="Artist"/> is an album's or a song's
/// billing, and a work's composer; <see cref="Count"/> an artist's albums, an album's songs, a work's songs.
/// </summary>
public sealed record SearchHit
{
    public required SearchKind Kind { get; init; }
    public string? Id { get; init; }
    public required string Title { get; init; }
    public string? Artist { get; init; }
    public string? ArtistId { get; init; }
    public string? Album { get; init; }
    public string? AlbumId { get; init; }
    public int? Year { get; init; }
    public IReadOnlyList<string> ReleaseTypes { get; init; } = [];
    public string? MusicBrainzId { get; init; }
    public bool HasCover { get; init; }
    public int? Count { get; init; }
}
