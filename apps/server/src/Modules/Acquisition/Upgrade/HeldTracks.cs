using Fonoteca.Sdk.Downloads;

namespace Fonoteca.Acquisition.Upgrade;

/// <summary>A track of an offered album, and whether the library holds it.</summary>
public sealed record OfferedTrackHeld(string Id, int Disc, int Position, string Title, long? DurationMs, bool Available, bool Held);

internal static class HeldTracks
{
    /// <summary>
    /// A track is held where a held file has its title (alike but for case and accents) or states its
    /// disc and number: a shop's "Come Together" and a file's "Come Together (Remastered)" share a place.
    /// </summary>
    public static IReadOnlyList<OfferedTrackHeld> Mark(IReadOnlyList<OfferedTrack> offered, IReadOnlyList<HeldSong> held)
    {
        var titles = held.Select(song => Names.Fold(song.Title)).ToHashSet();
        var places = held
            .Where(song => song.Track is not null)
            .Select(song => (song.Disc ?? 1, song.Track!.Value))
            .ToHashSet();
        return [.. offered.Select(track => new OfferedTrackHeld(
            track.Id,
            track.Disc,
            track.Position,
            track.Title,
            track.DurationMs,
            track.Available,
            titles.Contains(Names.Fold(track.Title)) || places.Contains((track.Disc, track.Position))))];
    }
}
