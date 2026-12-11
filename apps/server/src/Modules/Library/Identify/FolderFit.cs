using Fonoteca.Sdk.MusicBrainz;

namespace Fonoteca.Library.Identify;

/// <param name="Id">The file's key.</param>
/// <param name="Disc">The tag's, 0 where there is none.</param>
/// <param name="Track">The tag's, 0 where there is none.</param>
public sealed record FolderFile(string Id, string Title, TimeSpan? Length, int Disc, int Track);

/// <param name="Position">The album track the file is set beside; the track is null where the disc has none there.</param>
public sealed record Seat(FolderFile File, int Position, MusicBrainzTrack? Track, bool Fits);

/// <param name="Medium">The disc of the release the files were laid beside.</param>
/// <param name="FitCount">Files whose length is within <see cref="FolderFit.Tolerance"/> of their track's.</param>
public sealed record DiscFit(MusicBrainzMedium Medium, IReadOnlyList<Seat> Seats, int FitCount);

/// <summary>
/// Whether a folder's files are the tracks of a disc of a release: each file is laid beside the track at its
/// place, and fits where both lengths are known and within two seconds. A length nobody states is no fit,
/// since nothing then says the file is that track.
/// </summary>
public static class FolderFit
{
    public static readonly TimeSpan Tolerance = TimeSpan.FromSeconds(2);

    /// <summary>Files go by their track tags where every one has its own number, else by their order.</summary>
    public static DiscFit Lay(IReadOnlyList<FolderFile> files, MusicBrainzMedium medium)
    {
        var isNumbered = files.All(file => file.Track > 0) && files.Select(file => file.Track).Distinct().Count() == files.Count;
        var tracks = medium.Tracks.GroupBy(track => track.Position).ToDictionary(group => group.Key, group => group.First());
        var seats = files.Select((file, index) =>
        {
            var position = isNumbered ? file.Track : index + 1;
            tracks.TryGetValue(position, out var track);
            return new Seat(file, position, track, Fits(file, track));
        }).ToList();
        return new DiscFit(medium, seats, seats.Count(seat => seat.Fits));
    }

    /// <summary>
    /// The disc the files fit best; a tie goes to the disc the files' tags name, else the first. A wanted
    /// disc that the release has is taken as asked. Null where the release has no such disc or no discs.
    /// </summary>
    public static DiscFit? Choose(IReadOnlyList<FolderFile> files, IReadOnlyList<MusicBrainzMedium> media, int? wantedDisc)
    {
        var laid = media.Select(medium => Lay(files, medium)).ToList();
        if (wantedDisc is { } wanted)
        {
            return laid.FirstOrDefault(fit => fit.Medium.Position == wanted);
        }

        var taggedDisc = files.Where(file => file.Disc > 0).GroupBy(file => file.Disc).OrderByDescending(group => group.Count()).FirstOrDefault()?.Key;
        return laid
            .OrderByDescending(fit => fit.FitCount)
            .ThenByDescending(fit => fit.Medium.Position == taggedDisc)
            .ThenBy(fit => fit.Medium.Position)
            .FirstOrDefault();
    }

    private static bool Fits(FolderFile file, MusicBrainzTrack? track) =>
        file.Length is { } held
        && track?.LengthMilliseconds is { } stated
        && (held - TimeSpan.FromMilliseconds(stated)).Duration() <= Tolerance;
}
