namespace Fonoteca.OpenSubsonic.Lyrics;

/// <summary>The spec's <c>Lyrics</c>.</summary>
public sealed record PlainLyrics
{
    public required string Value { get; init; }
    public string? Artist { get; init; }
    public string? Title { get; init; }
}

public sealed record LyricsList
{
    public IReadOnlyList<StructuredLyrics>? StructuredLyrics { get; init; }
}

public sealed record StructuredLyrics
{
    public required string Lang { get; init; }
    public required bool Synced { get; init; }
    public required IReadOnlyList<LyricLine> Line { get; init; }
    public string? DisplayArtist { get; init; }
    public string? DisplayTitle { get; init; }
    public double? Offset { get; init; }
    public string? Kind { get; init; }
    public IReadOnlyList<LyricAgent>? Agents { get; init; }
    public IReadOnlyList<CueLine>? CueLine { get; init; }
}

/// <summary>The spec's <c>Line</c>.</summary>
public sealed record LyricLine
{
    public required string Value { get; init; }
    public long? Start { get; init; }
    public long? End { get; init; }
}

/// <summary>The spec's <c>Agent</c>.</summary>
public sealed record LyricAgent
{
    public required string Id { get; init; }
    public required string Role { get; init; }
    public string? Name { get; init; }
}

public sealed record CueLine
{
    public required int Index { get; init; }
    public long? Start { get; init; }
    public long? End { get; init; }
    public required string Value { get; init; }
    public string? AgentId { get; init; }
    public required IReadOnlyList<LyricCue> Cue { get; init; }
}

/// <summary>The spec's <c>Cue</c>.</summary>
public sealed record LyricCue
{
    public required long Start { get; init; }
    public long? End { get; init; }
    public required int ByteStart { get; init; }
    public required int ByteEnd { get; init; }
    public required string Value { get; init; }
}
