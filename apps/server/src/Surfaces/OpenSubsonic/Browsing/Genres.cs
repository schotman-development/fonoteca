namespace Fonoteca.OpenSubsonic.Browsing;

public sealed record Genre
{
    public required string Value { get; init; }
    public required int SongCount { get; init; }
    public required int AlbumCount { get; init; }
}

public sealed record Genres
{
    public IReadOnlyList<Genre>? Genre { get; init; }
}
