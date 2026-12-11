using Fonoteca.Sdk.MusicBrainz;

namespace Fonoteca.Library.Incomplete;

/// <param name="Disc">From 1.</param>
public sealed record MissingTrack(int Disc, int Position, string Title);

/// <param name="Missing">Empty where the files carry no track numbers to say which.</param>
internal sealed record Shortfall(int Expected, int Held, IReadOnlyList<MissingTrack> Missing)
{
    /// <summary>What a person's answer was given about: it stands only while the album is as short as it was.</summary>
    public string Basis => $"{Held}/{Expected}";
}

/// <summary>
/// Whether an album holds fewer tracks than the edition its files claim. The tracks are matched by
/// disc and position where every file states both; otherwise only the counts can be compared, since
/// guessing which track a file is would name a track missing that is on disk.
/// </summary>
internal static class IncompleteRule
{
    public static Shortfall? Judge(IReadOnlyList<MusicBrainzMedium> media, IReadOnlyList<(int Disc, int Track)> held)
    {
        var expected = media
            .SelectMany(medium => medium.Tracks.Select(track => new MissingTrack(medium.Position, track.Position, track.Title)))
            .ToList();
        if (expected.Count == 0)
        {
            return null;
        }

        var places = held.Select(file => (Disc: file.Disc > 0 ? file.Disc : media.Count == 1 ? 1 : 0, file.Track)).ToList();
        var isNumbered = places.All(place => place.Disc > 0 && place.Track > 0);
        if (!isNumbered)
        {
            return held.Count < expected.Count ? new Shortfall(expected.Count, held.Count, []) : null;
        }

        var heldPlaces = places.ToHashSet();
        var missing = expected.Where(track => !heldPlaces.Contains((track.Disc, track.Position))).ToList();
        return missing.Count == 0 ? null : new Shortfall(expected.Count, expected.Count - missing.Count, missing);
    }
}
