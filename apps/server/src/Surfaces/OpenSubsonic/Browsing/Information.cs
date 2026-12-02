namespace Fonoteca.OpenSubsonic.Browsing;

public sealed record AlbumInfo
{
    public string? Notes { get; init; }
    public string? MusicBrainzId { get; init; }
    public string? LastFmUrl { get; init; }
    public string? SmallImageUrl { get; init; }
    public string? MediumImageUrl { get; init; }
    public string? LargeImageUrl { get; init; }
}

public sealed record ArtistInfo
{
    public string? Biography { get; init; }
    public string? MusicBrainzId { get; init; }
    public string? LastFmUrl { get; init; }
    public string? SmallImageUrl { get; init; }
    public string? MediumImageUrl { get; init; }
    public string? LargeImageUrl { get; init; }
    public IReadOnlyList<Artist>? SimilarArtist { get; init; }
}

public sealed record ArtistInfo2
{
    public string? Biography { get; init; }
    public string? MusicBrainzId { get; init; }
    public string? LastFmUrl { get; init; }
    public string? SmallImageUrl { get; init; }
    public string? MediumImageUrl { get; init; }
    public string? LargeImageUrl { get; init; }
    public IReadOnlyList<ArtistID3>? SimilarArtist { get; init; }
}
