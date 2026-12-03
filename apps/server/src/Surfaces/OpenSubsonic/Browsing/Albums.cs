using System.Diagnostics.CodeAnalysis;
using Fonoteca.OpenSubsonic.Media;

namespace Fonoteca.OpenSubsonic.Browsing;

public record AlbumID3
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public string? Version { get; init; }
    public string? Artist { get; init; }
    public string? ArtistId { get; init; }
    public string? CoverArt { get; init; }
    public required int SongCount { get; init; }
    public required int Duration { get; init; }
    public long? PlayCount { get; init; }
    public required DateTimeOffset Created { get; init; }
    public DateTimeOffset? Starred { get; init; }
    public int? Year { get; init; }
    public string? Genre { get; init; }
    public DateTimeOffset? Played { get; init; }
    public int? UserRating { get; init; }
    public double? AverageRating { get; init; }
    public IReadOnlyList<RecordLabel>? RecordLabels { get; init; }
    public string? MusicBrainzId { get; init; }
    public IReadOnlyList<ItemGenre>? Genres { get; init; }
    public IReadOnlyList<ArtistID3>? Artists { get; init; }
    public string? DisplayArtist { get; init; }
    public IReadOnlyList<string>? ReleaseTypes { get; init; }
    public IReadOnlyList<string>? Moods { get; init; }
    public string? SortName { get; init; }
    public ItemDate? OriginalReleaseDate { get; init; }
    public ItemDate? ReleaseDate { get; init; }
    public bool? IsCompilation { get; init; }
    public string? ExplicitStatus { get; init; }
    public IReadOnlyList<DiscTitle>? DiscTitles { get; init; }
}

public sealed record AlbumID3WithSongs : AlbumID3
{
    public AlbumID3WithSongs()
    {
    }

    [SetsRequiredMembers]
    public AlbumID3WithSongs(AlbumID3 album)
        : base(album)
    {
        Song = [];
    }

    public required IReadOnlyList<Child> Song { get; init; }
}

public sealed record RecordLabel
{
    public required string Name { get; init; }
}

public sealed record DiscTitle
{
    public required int Disc { get; init; }
    public required string Title { get; init; }
    public string? CoverArt { get; init; }
}
