using Fonoteca.Library.Browsing;

namespace Fonoteca.Library.Catalogue;

/// <summary>An album opened: what the list says of it, its songs as held, who made them and what its tags say.</summary>
public sealed record AlbumRecord(
    AlbumListEntry Entry,
    AlbumSummary Album,
    TimeSpan Duration,
    IReadOnlyList<AlbumTrack> Tracks,
    IReadOnlyList<CreditGroup> CreditGroups,
    AlbumTags Tags);

/// <summary>
/// A song as the album holds it. <see cref="Performer"/> is set only where the song is billed to somebody
/// other than the album's artist; <see cref="Artist"/> is the billing as printed either way.
/// </summary>
public sealed record AlbumTrack
{
    public required string Id { get; init; }
    public required string Title { get; init; }
    public int? Disc { get; init; }
    public int? Track { get; init; }
    public string? Artist { get; init; }
    public string? Performer { get; init; }
    public TimeSpan? Duration { get; init; }
    public required string Format { get; init; }
    public required long Size { get; init; }

    /// <summary>The file's name; <see cref="Path"/> is under its music root.</summary>
    public required string FileName { get; init; }

    public required string Path { get; init; }
    public string? RecordingId { get; init; }
}

/// <summary>The tags an album page shows and edits, as the files say them.</summary>
public sealed record AlbumTags
{
    public required string Title { get; init; }
    public string? AlbumArtist { get; init; }
    public string? SortName { get; init; }
    public IReadOnlyList<string> Types { get; init; } = [];
    public PartialDate? Released { get; init; }
    public PartialDate? OriginalDate { get; init; }
    public IReadOnlyList<string> Labels { get; init; } = [];
    public IReadOnlyList<string> Genres { get; init; } = [];
    public string? MusicBrainzReleaseId { get; init; }

    /// <summary>The album's own folder under its music root, where it has one.</summary>
    public string? Folder { get; init; }
}
