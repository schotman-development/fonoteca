using Fonoteca.OpenSubsonic.Media;

namespace Fonoteca.OpenSubsonic.Browsing;

/// <summary>An artist as the folder views name one.</summary>
public sealed record Artist
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public string? ArtistImageUrl { get; init; }
    public string? CoverArt { get; init; }
    public DateTimeOffset? Starred { get; init; }
    public int? UserRating { get; init; }
    public double? AverageRating { get; init; }
}

/// <summary>The spec's <c>Index</c>.</summary>
public sealed record FolderIndex
{
    public required string Name { get; init; }
    public IReadOnlyList<Artist>? Artist { get; init; }
}

public sealed record Indexes
{
    public required string IgnoredArticles { get; init; }
    public required long LastModified { get; init; }
    public IReadOnlyList<Artist>? Shortcut { get; init; }
    public IReadOnlyList<Child>? Child { get; init; }
    public IReadOnlyList<FolderIndex>? Index { get; init; }
}

/// <summary>The spec's <c>Directory</c>.</summary>
public sealed record MusicDirectory
{
    public required string Id { get; init; }
    public string? Parent { get; init; }
    public required string Name { get; init; }
    public DateTimeOffset? Starred { get; init; }
    public int? UserRating { get; init; }
    public double? AverageRating { get; init; }
    public long? PlayCount { get; init; }
    public IReadOnlyList<Child>? Child { get; init; }
}
