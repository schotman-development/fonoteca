using System.Text.Json.Serialization;
using Fonoteca.Library.Browsing;
using Fonoteca.Library.Quality;

namespace Fonoteca.Library.Catalogue;

/// <summary>What is wrong with an album, most pressing first.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum AlbumStatus
{
    /// <summary>A folder of songs no album tag names.</summary>
    Unidentified,

    /// <summary>The same album, by its name and billing, in more than one folder.</summary>
    Duplicate,

    /// <summary>Lossy, so there is better to be had.</summary>
    Upgrade,
}

/// <summary>An album tag that is not there, and what the Home page counts.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum AlbumHealth
{
    NoMusicBrainz,

    /// <summary>No genre, or no label.</summary>
    Incomplete,

    NoCover,
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum AlbumSort
{
    RecentlyAdded,
    Name,
    Artist,
    Year,
}

/// <summary>
/// One row of the album list: an album, or a folder of songs with no album tag, which is listed so it
/// can be found (<see cref="IsFolder"/>, <see cref="Name"/> its path, <see cref="Id"/> a folder's).
/// A cover is served under the id, whichever it is.
/// </summary>
public sealed record AlbumListEntry
{
    public required string Id { get; init; }
    public required bool IsFolder { get; init; }
    public required string Name { get; init; }
    public string? Artist { get; init; }
    public string? ArtistId { get; init; }
    public int? Year { get; init; }
    public required int SongCount { get; init; }
    public required DateTimeOffset Added { get; init; }
    public required bool HasCover { get; init; }
    public string? Format { get; init; }
    public QualityClass? Quality { get; init; }
    public IReadOnlyList<AlbumStatus> Statuses { get; init; } = [];
    public string? MusicBrainzId { get; init; }
}

public sealed record AlbumListQuery(MusicScope Scope)
{
    public string Text { get; init; } = "";
    public AlbumHealth? Health { get; init; }
    public AlbumStatus? Status { get; init; }
    public AlbumSort Sort { get; init; } = AlbumSort.RecentlyAdded;
    public int Offset { get; init; }
    public int Count { get; init; } = Paging.DefaultCount;
}
