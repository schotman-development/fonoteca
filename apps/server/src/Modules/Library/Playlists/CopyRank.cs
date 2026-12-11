namespace Fonoteca.Library.Playlists;

/// <summary>A file of a song, as far as ranking it against its other copies needs.</summary>
internal interface ICopy
{
    int RootId { get; }
    string Path { get; }
    int? BitDepth { get; }
    int? SamplingRate { get; }
    int? BitRateKbps { get; }
}

/// <summary>Which copy of a song a playlist names: deeper, then faster, then more bits, then the first by root and path.</summary>
internal static class CopyRank
{
    public static TCopy Best<TCopy>(IEnumerable<TCopy> copies)
        where TCopy : ICopy =>
        copies.OrderByDescending(copy => copy.BitDepth ?? 0)
            .ThenByDescending(copy => copy.SamplingRate ?? 0)
            .ThenByDescending(copy => copy.BitRateKbps ?? 0)
            .ThenBy(copy => copy.RootId)
            .ThenBy(copy => copy.Path, StringComparer.Ordinal)
            .First();
}
