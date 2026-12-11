namespace Fonoteca.Library.Playlists;

/// <summary>
/// One song's lines in a playlist file. The song's id and recording ride along as comments so that a
/// line can follow its song when the file moves, and the title and artist stay for a song the library
/// has lost. <see cref="Foreign"/> is whatever else another program wrote above the line, kept as it came.
/// </summary>
internal sealed record PlaylistEntry(string Location)
{
    public string? Title { get; init; }
    public string? Artist { get; init; }
    public int? Seconds { get; init; }
    public string? SongId { get; init; }
    public string? RecordingId { get; init; }
    public IReadOnlyList<string> Foreign { get; init; } = [];
}

/// <summary>A playlist file as the library keeps it; a file with no header of ours is public and ownerless.</summary>
internal sealed record PlaylistDocument
{
    public string? Name { get; init; }
    public string? Comment { get; init; }
    public string? Owner { get; init; }
    public bool IsPrivate { get; init; }

    /// <summary>The smart playlist's rules as JSON; null for a static playlist.</summary>
    public string? SmartRules { get; init; }

    public IReadOnlyList<PlaylistEntry> Entries { get; init; } = [];

    /// <summary>Comments after the last line, kept as they came.</summary>
    public IReadOnlyList<string> Trailer { get; init; } = [];
}
