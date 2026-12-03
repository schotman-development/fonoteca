using System.Diagnostics.CodeAnalysis;

namespace Fonoteca.OpenSubsonic.Browsing;

public record ArtistID3
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public string? CoverArt { get; init; }
    public string? ArtistImageUrl { get; init; }
    public int? AlbumCount { get; init; }
    public DateTimeOffset? Starred { get; init; }
    public int? UserRating { get; init; }
    public double? AverageRating { get; init; }
    public string? MusicBrainzId { get; init; }
    public string? SortName { get; init; }
    public string? Disambiguation { get; init; }
    public IReadOnlyList<string>? Roles { get; init; }
}

public sealed record ArtistWithAlbumsID3 : ArtistID3
{
    public ArtistWithAlbumsID3()
    {
    }

    [SetsRequiredMembers]
    public ArtistWithAlbumsID3(ArtistID3 artist)
        : base(artist)
    {
        Album = [];
    }

    public required IReadOnlyList<AlbumID3> Album { get; init; }
}

public sealed record IndexID3
{
    public required string Name { get; init; }
    public IReadOnlyList<ArtistID3>? Artist { get; init; }
}

public sealed record ArtistsID3
{
    public string? IgnoredArticles { get; init; }
    public IReadOnlyList<IndexID3>? Index { get; init; }
}
