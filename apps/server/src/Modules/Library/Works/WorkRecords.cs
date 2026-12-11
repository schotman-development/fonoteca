using System.Text.Json.Serialization;
using Fonoteca.Library.Browsing;
using Fonoteca.Library.Catalogue;

namespace Fonoteca.Library.Works;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum WorkSort
{
    Title,
    MostRecordings,
}

public sealed record WorkListQuery(MusicScope Scope)
{
    public string Text { get; init; } = "";
    public WorkSort Sort { get; init; } = WorkSort.Title;
    public int Offset { get; init; }
    public int Count { get; init; } = Paging.DefaultCount;
}

/// <summary>
/// One row of the works list. <see cref="Covers"/> are album ids (a cover is served under an album's id), at
/// most four, of albums that have one; <see cref="Writers"/> are the composers and lyricists the tags name.
/// </summary>
public sealed record WorkListEntry
{
    public required string Id { get; init; }
    public required string Title { get; init; }
    public string? Kind { get; init; }
    public string? MusicBrainzId { get; init; }
    public required IReadOnlyList<string> Writers { get; init; }
    public required IReadOnlyList<string> Covers { get; init; }
    public required int RecordingCount { get; init; }
}

/// <summary>A line of a work's credits: the role as the screen words it, and who.</summary>
public sealed record WorkCredit(string Role, string Name);

/// <summary>One held song of a work, with what tells it apart from the work's other recordings.</summary>
public sealed record WorkRecording
{
    public required string SongId { get; init; }
    public required string Title { get; init; }
    public string? Performer { get; init; }
    public string? PerformerId { get; init; }
    public string? AlbumId { get; init; }
    public string? Album { get; init; }

    /// <summary>The album's edition note, such as "Deluxe Edition".</summary>
    public string? Edition { get; init; }

    public int? Year { get; init; }
    public TimeSpan? Duration { get; init; }
    public required string Format { get; init; }
    public required bool HasCover { get; init; }
}

/// <summary>A work and every recording of it held in the scope; recordings not held are not known from tags.</summary>
public sealed record WorkRecord(WorkListEntry Entry, IReadOnlyList<WorkCredit> Credits, IReadOnlyList<WorkRecording> Recordings);
