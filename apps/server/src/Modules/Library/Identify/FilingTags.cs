using System.Globalization;
using Fonoteca.Library.Writing;
using Fonoteca.Sdk.MusicBrainz;

namespace Fonoteca.Library.Identify;

/// <summary>
/// The tags filing a folder under a disc of a release asks of each file, handed to the one tag planner that
/// the album screen's edits go through. A file left out, and one with no track at its place, is asked nothing.
/// </summary>
public static class FilingTags
{
    public static IReadOnlyList<FileTagging> For(MusicBrainzRelease release, DiscFit fit, IReadOnlySet<string> leftOut)
    {
        var year = FilingPlans.YearOf(release.Date);
        return [.. fit.Seats
            .Where(seat => seat.Track is not null && !leftOut.Contains(seat.File.Id))
            .Select(seat =>
            {
                var tags = TagSet.Empty
                    .With(TagField.Album, release.Title)
                    .With(TagField.AlbumArtist, release.ArtistCredit ?? "")
                    .With(TagField.Track, seat.Position.ToString(CultureInfo.InvariantCulture))
                    .With(TagField.ReleaseId, release.Id.ToString())
                    .With(TagField.Title, TitleChange.IsCorrected(seat.File.Title, seat.Track!.Title) ? seat.Track.Title : seat.File.Title);
                if (year is { } released)
                {
                    tags = tags.With(TagField.Date, released.ToString("0000", CultureInfo.InvariantCulture));
                }

                if (release.Media.Count > 1)
                {
                    tags = tags.With(TagField.Disc, fit.Medium.Position.ToString(CultureInfo.InvariantCulture));
                }

                if (seat.Track.RecordingId is { } recording)
                {
                    tags = tags.With(TagField.RecordingId, recording.ToString());
                }

                return new FileTagging(seat.File.Id, tags);
            })];
    }
}
