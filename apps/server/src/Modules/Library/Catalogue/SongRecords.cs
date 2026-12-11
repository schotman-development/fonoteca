using System.Text.Json.Serialization;
using Fonoteca.Library.Browsing;

namespace Fonoteca.Library.Catalogue;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum SongSort
{
    Title,
    Artist,
    RecentlyAdded,
}

public sealed record SongListQuery(MusicScope Scope)
{
    public string Text { get; init; } = "";
    public SongSort Sort { get; init; } = SongSort.Artist;
    public int Offset { get; init; }
    public int Count { get; init; } = Paging.DefaultCount;
}

/// <summary>A song once, as its first copy. A cover is served under the song's id.</summary>
public sealed record SongListEntry
{
    public required string Id { get; init; }
    public required string Title { get; init; }
    public string? Artist { get; init; }
    public string? ArtistId { get; init; }
    public string? AlbumId { get; init; }
    public string? Album { get; init; }
    public int? Year { get; init; }
    public int? Disc { get; init; }
    public int? Track { get; init; }
    public TimeSpan? Duration { get; init; }
    public required string Format { get; init; }
    public required long Size { get; init; }
    public required DateTimeOffset Added { get; init; }
    public required bool HasCover { get; init; }
}
