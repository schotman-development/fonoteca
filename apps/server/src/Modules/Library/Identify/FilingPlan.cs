using Fonoteca.Sdk.MusicBrainz;

namespace Fonoteca.Library.Identify;

public sealed record Change<T>(T? From, T? To);

/// <param name="IsLeftOut">A person chose to leave the file out: it is neither titled nor given ids.</param>
/// <param name="AlbumTitle">Null where the disc has no track at the file's place.</param>
public sealed record TitleRow(
    string FileId,
    int Position,
    string FileTitle,
    string? AlbumTitle,
    bool IsCorrected,
    bool IsLeftOut,
    TimeSpan? FileLength,
    TimeSpan? TrackLength,
    bool Fits);

/// <summary>What the folder's own tags say of the album: what filing would change.</summary>
public sealed record TaggedFacts(string? Album, string? AlbumArtist, int? Year, int? Disc);

/// <summary>
/// What filing the folder under a disc of a release changes, as facts for a screen to word. Nothing is
/// written by asking for it. <see cref="ToFolder"/> is under the same music root.
/// </summary>
/// <param name="FilesGainingIds">Files seated on a track, which would carry the release's and the recording's MusicBrainz ids.</param>
/// <param name="UnseatedFiles">Files with no track to sit beside and not left out: filing is refused until a person leaves them out.</param>
public sealed record FilingPlan(
    string FromFolder,
    string ToFolder,
    Change<string> Album,
    Change<string> AlbumArtist,
    Change<int?> Year,
    int? DiscFrom,
    int Disc,
    int DiscCount,
    int FilesGainingIds,
    int TitlesCorrected,
    int UnseatedFiles,
    IReadOnlyList<TitleRow> Titles);

public static class FilingPlans
{
    public static FilingPlan Build(
        string fromFolder,
        TaggedFacts tagged,
        MusicBrainzRelease release,
        DiscFit fit,
        IReadOnlySet<string> leftOut)
    {
        var year = YearOf(release.Date);
        var titles = fit.Seats.Select(seat => new TitleRow(
            seat.File.Id,
            seat.Position,
            seat.File.Title,
            seat.Track?.Title,
            seat.Track is not null && TitleChange.IsCorrected(seat.File.Title, seat.Track.Title),
            leftOut.Contains(seat.File.Id),
            seat.File.Length,
            seat.Track?.LengthMilliseconds is { } milliseconds ? TimeSpan.FromMilliseconds(milliseconds) : null,
            seat.Fits)).ToList();
        var kept = titles.Where(row => !row.IsLeftOut).ToList();
        return new FilingPlan(
            fromFolder,
            FilingLayout.FolderFor(release.ArtistCredit, release.Title, year, fit.Medium.Position, release.Media.Count),
            new(tagged.Album, release.Title),
            new(tagged.AlbumArtist, release.ArtistCredit),
            new(tagged.Year, year),
            tagged.Disc,
            fit.Medium.Position,
            release.Media.Count,
            kept.Count(row => row.AlbumTitle is not null),
            kept.Count(row => row.IsCorrected),
            kept.Count(row => row.AlbumTitle is null),
            titles);
    }

    /// <summary>The year of a date MusicBrainz states in part: "1969" and "1969-09" are 1969.</summary>
    public static int? YearOf(string? date) =>
        date is { Length: >= 4 } && int.TryParse(date.AsSpan(0, 4), out var year) ? year : null;
}
