using Fonoteca.OpenSubsonic.Browsing;
using Fonoteca.OpenSubsonic.Media;

namespace Fonoteca.OpenSubsonic.Searching;

public sealed record SearchResult2
{
    public IReadOnlyList<Artist>? Artist { get; init; }
    public IReadOnlyList<Child>? Album { get; init; }
    public IReadOnlyList<Child>? Song { get; init; }
}

public sealed record SearchResult3
{
    public IReadOnlyList<ArtistID3>? Artist { get; init; }
    public IReadOnlyList<AlbumID3>? Album { get; init; }
    public IReadOnlyList<Child>? Song { get; init; }
}
