namespace Fonoteca.OpenSubsonic.Media;

/// <summary>A list of songs, as the random, by-genre, similar and top song methods answer.</summary>
public sealed record Songs
{
    public IReadOnlyList<Child>? Song { get; init; }
}
