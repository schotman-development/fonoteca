namespace Fonoteca.OpenSubsonic.Media;

public sealed record ItemGenre
{
    public required string Name { get; init; }
}

public sealed record ReplayGain
{
    public double? TrackGain { get; init; }
    public double? AlbumGain { get; init; }
    public double? TrackPeak { get; init; }
    public double? AlbumPeak { get; init; }
    public double? BaseGain { get; init; }
    public double? FallbackGain { get; init; }
}

public sealed record Work
{
    public required string Name { get; init; }
    public string? MusicBrainzId { get; init; }
}

public sealed record Movement
{
    public required string Name { get; init; }
    public int? Number { get; init; }
    public int? Count { get; init; }
}

/// <summary>A date as far as it is known.</summary>
public sealed record ItemDate
{
    public int? Year { get; init; }
    public int? Month { get; init; }
    public int? Day { get; init; }
}
