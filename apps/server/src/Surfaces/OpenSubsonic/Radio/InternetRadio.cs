namespace Fonoteca.OpenSubsonic.Radio;

public sealed record InternetRadioStation
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string StreamUrl { get; init; }
    public string? HomePageUrl { get; init; }
    public string? CoverArt { get; init; }
}

public sealed record InternetRadioStations
{
    public IReadOnlyList<InternetRadioStation>? InternetRadioStation { get; init; }
}
