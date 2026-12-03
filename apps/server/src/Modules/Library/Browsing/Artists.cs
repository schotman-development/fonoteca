namespace Fonoteca.Library.Browsing;

/// <summary>An artist as a song or an album names one.</summary>
public sealed record ArtistReference(string Id, string Name);

public sealed record ArtistSummary
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required int AlbumCount { get; init; }
    public string? SortName { get; init; }
    public string? Disambiguation { get; init; }
    public string? MusicBrainzId { get; init; }
    public IReadOnlyList<string> Roles { get; init; } = [];
    public bool HasCover { get; init; }
}

public sealed record ArtistDetails(ArtistSummary Artist, IReadOnlyList<AlbumSummary> Albums);
