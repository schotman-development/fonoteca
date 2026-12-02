using Fonoteca.OpenSubsonic.Browsing;

namespace Fonoteca.OpenSubsonic.Media;

public sealed record Contributor
{
    public required string Role { get; init; }
    public string? SubRole { get; init; }
    public required ArtistID3 Artist { get; init; }
}
