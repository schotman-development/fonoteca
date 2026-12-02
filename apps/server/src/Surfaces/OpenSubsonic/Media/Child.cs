using Fonoteca.OpenSubsonic.Browsing;

namespace Fonoteca.OpenSubsonic.Media;

/// <summary>A song, or a folder in the folder views.</summary>
public record Child
{
    public required string Id { get; init; }
    public string? Parent { get; init; }
    public required bool IsDir { get; init; }
    public required string Title { get; init; }
    public string? Name { get; init; }
    public int? SongCount { get; init; }
    public string? Album { get; init; }
    public string? Artist { get; init; }
    public int? Track { get; init; }
    public int? Year { get; init; }
    public string? Genre { get; init; }
    public string? CoverArt { get; init; }
    public long? Size { get; init; }
    public string? ContentType { get; init; }
    public string? Suffix { get; init; }
    public string? TranscodedContentType { get; init; }
    public string? TranscodedSuffix { get; init; }
    public int? Duration { get; init; }
    public int? BitRate { get; init; }
    public int? BitDepth { get; init; }
    public int? SamplingRate { get; init; }
    public int? ChannelCount { get; init; }
    public string? Path { get; init; }
    public bool? IsVideo { get; init; }
    public int? UserRating { get; init; }
    public double? AverageRating { get; init; }
    public long? PlayCount { get; init; }
    public int? DiscNumber { get; init; }
    public DateTimeOffset? Created { get; init; }
    public DateTimeOffset? Starred { get; init; }
    public string? AlbumId { get; init; }
    public string? ArtistId { get; init; }
    public string? Type { get; init; }
    public string? MediaType { get; init; }
    public long? BookmarkPosition { get; init; }
    public int? OriginalWidth { get; init; }
    public int? OriginalHeight { get; init; }
    public DateTimeOffset? Played { get; init; }
    public int? Bpm { get; init; }
    public string? Comment { get; init; }
    public string? SortName { get; init; }
    public string? MusicBrainzId { get; init; }
    public IReadOnlyList<string>? Isrc { get; init; }
    public IReadOnlyList<ItemGenre>? Genres { get; init; }
    public IReadOnlyList<ArtistID3>? Artists { get; init; }
    public string? DisplayArtist { get; init; }
    public IReadOnlyList<ArtistID3>? AlbumArtists { get; init; }
    public string? DisplayAlbumArtist { get; init; }
    public IReadOnlyList<Contributor>? Contributors { get; init; }
    public string? DisplayComposer { get; init; }
    public IReadOnlyList<string>? Moods { get; init; }
    public ReplayGain? ReplayGain { get; init; }
    public string? ExplicitStatus { get; init; }
    public IReadOnlyList<Work>? Works { get; init; }
    public IReadOnlyList<Movement>? Movements { get; init; }
    public IReadOnlyList<string>? Groupings { get; init; }
}
