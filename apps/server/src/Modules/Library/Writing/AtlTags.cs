using System.Globalization;
using ATL;

namespace Fonoteca.Library.Writing;

/// <summary>
/// Reads and writes a file's tags with ATL, which parses and renders whole files and damages what it does
/// not understand. So a write is made on a copy beside the file, read back, compared with what was meant and
/// with what was there, and only then put in the file's place: a file that fails is never touched.
/// </summary>
internal static class AtlTags
{
    private static readonly TimeSpan DurationTolerance = TimeSpan.FromMilliseconds(100);

    /// <summary>The fields ATL has no property for, by the name each is written under where the file has none.</summary>
    private static readonly Dictionary<TagField, string> ExtraKeys = new()
    {
        [TagField.ReleaseId] = "MUSICBRAINZALBUMID",
        [TagField.RecordingId] = "MUSICBRAINZTRACKID",
        [TagField.ReplayGainTrackGain] = "REPLAYGAIN_TRACK_GAIN",
        [TagField.ReplayGainTrackPeak] = "REPLAYGAIN_TRACK_PEAK",
    };

    private static readonly HashSet<string> ExtraReadNames = [.. ExtraKeys.Values.Select(Reduced)];

    static AtlTags() => Settings.DisplayValueSeparator = TagPlanner.ValueSeparator;

    /// <exception cref="TagWriteRefusedException">The file cannot be parsed.</exception>
    public static TagSet Read(string path) => Inspect(path).Fields;

    /// <summary>Applies the changes to the file, or throws and leaves it as it was.</summary>
    /// <exception cref="TagWriteRefusedException">ATL could not write it, or it did not read back as asked.</exception>
    public static void Write(string path, IReadOnlyList<FieldChange> changes)
    {
        var before = Inspect(path);
        var staged = Path.Combine(Path.GetDirectoryName(path)!, $".fonoteca-{Guid.NewGuid():N}{Path.GetExtension(path)}");
        File.Copy(path, staged);
        var isReplaced = false;
        try
        {
            Apply(staged, changes);
            Verify(before, Inspect(staged), changes);
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(staged, File.GetUnixFileMode(path));
            }

            File.Move(staged, path, overwrite: true);
            isReplaced = true;
        }
        finally
        {
            if (!isReplaced)
            {
                File.Delete(staged);
            }
        }
    }

    private static void Apply(string path, IReadOnlyList<FieldChange> changes)
    {
        try
        {
            var track = new Track(path);
            foreach (var change in changes)
            {
                Set(track, change.Field, change.To);
            }

            if (!track.Save())
            {
                throw new TagWriteRefusedException("The tags could not be saved");
            }
        }
#pragma warning disable CA1031 // Tag parsers throw whatever they like; whatever it was, the file is unwritable.
        catch (Exception exception) when (exception is not (TagWriteRefusedException or OperationCanceledException))
#pragma warning restore CA1031
        {
            throw new TagWriteRefusedException("The tags could not be written", exception);
        }
    }

    private static void Set(Track track, TagField field, IReadOnlyList<string> values)
    {
        var text = string.Join(TagPlanner.ValueSeparator, values);
        switch (field)
        {
            case TagField.Title: track.Title = text; break;
            case TagField.Artist: track.Artist = text; break;
            case TagField.Album: track.Album = text; break;
            case TagField.AlbumArtist: track.AlbumArtist = text; break;
            case TagField.Composer: track.Composer = text; break;
            case TagField.Genre: track.Genre = text; break;
            case TagField.TitleSort: track.SortTitle = text; break;
            case TagField.ArtistSort: track.SortArtist = text; break;
            case TagField.AlbumSort: track.SortAlbum = text; break;
            case TagField.AlbumArtistSort: track.SortAlbumArtist = text; break;
            case TagField.Label: track.Publisher = text; break;
            case TagField.Comment: track.Comment = text; break;
            case TagField.Track: track.TrackNumber = values.Count == 0 ? null : int.Parse(text, CultureInfo.InvariantCulture); break;
            case TagField.Disc: track.DiscNumber = values.Count == 0 ? null : int.Parse(text, CultureInfo.InvariantCulture); break;
            case TagField.Date: track.Date = values.Count == 0 ? null : ParseDate(text); break;
            default: SetExtra(track, field, values); break;
        }
    }

    private static void SetExtra(Track track, TagField field, IReadOnlyList<string> values)
    {
        var key = track.AdditionalFields.Keys.FirstOrDefault(each => Reduced(each) == Reduced(ExtraKeys[field]))
            ?? ExtraKeys[field];
        if (values.Count == 0)
        {
            track.AdditionalFields.Remove(key);
            return;
        }

        track.AdditionalFields[key] = values[0];
    }

    private static DateTime ParseDate(string text) =>
        text.Length == 4
            ? new DateTime(int.Parse(text, CultureInfo.InvariantCulture), 1, 1)
            : DateTime.ParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static Reading Inspect(string path)
    {
        try
        {
            var track = new Track(path);
            var fields = new Dictionary<TagField, IReadOnlyList<string>>
            {
                [TagField.Title] = Split(track.Title),
                [TagField.Artist] = Split(track.Artist),
                [TagField.Album] = Split(track.Album),
                [TagField.AlbumArtist] = Split(track.AlbumArtist),
                [TagField.Composer] = Split(track.Composer),
                [TagField.Genre] = Split(track.Genre),
                [TagField.TitleSort] = Split(track.SortTitle),
                [TagField.ArtistSort] = Split(track.SortArtist),
                [TagField.AlbumSort] = Split(track.SortAlbum),
                [TagField.AlbumArtistSort] = Split(track.SortAlbumArtist),
                [TagField.Label] = Split(track.Publisher),
                [TagField.Comment] = Split(track.Comment),
                [TagField.Track] = Number(track.TrackNumber),
                [TagField.Disc] = Number(track.DiscNumber),
                [TagField.Date] = DateOf(track.Date),
            };
            foreach (var (field, written) in ExtraKeys)
            {
                fields[field] = Split(track.AdditionalFields.FirstOrDefault(each => Reduced(each.Key) == Reduced(written)).Value);
            }

            var carried = track.AdditionalFields
                .Where(each => !ExtraReadNames.Contains(Reduced(each.Key)))
                .ToDictionary(each => each.Key, each => each.Value, StringComparer.Ordinal);
            return new Reading(new TagSet(fields), carried, track.EmbeddedPictures.Count, TimeSpan.FromMilliseconds(track.DurationMs));
        }
#pragma warning disable CA1031 // Tag parsers throw whatever they like.
        catch (Exception exception) when (exception is not OperationCanceledException)
#pragma warning restore CA1031
        {
            throw new TagWriteRefusedException("The tags cannot be read", exception);
        }
    }

    /// <summary>Everything in the file that is not meant to change must read back as it was.</summary>
    internal static void Verify(Reading before, Reading after, IReadOnlyList<FieldChange> changes)
    {
        var meant = changes.ToDictionary(change => change.Field, change => change.To);
        foreach (var field in Enum.GetValues<TagField>())
        {
            var expected = meant.GetValueOrDefault(field) ?? before.Fields.Get(field);
            if (!TagPlanner.Normalised(field, expected).SequenceEqual(TagPlanner.Normalised(field, after.Fields.Get(field)), StringComparer.Ordinal))
            {
                throw new TagWriteRefusedException($"{field} did not read back as written");
            }
        }

        if (!before.Carried.OrderBy(each => each.Key, StringComparer.Ordinal).SequenceEqual(after.Carried.OrderBy(each => each.Key, StringComparer.Ordinal)))
        {
            throw new TagWriteRefusedException("The write changed tags it was not asked to change");
        }

        if (before.Pictures != after.Pictures)
        {
            throw new TagWriteRefusedException("The write lost a picture");
        }

        if ((before.Duration - after.Duration).Duration() > DurationTolerance)
        {
            throw new TagWriteRefusedException("The write changed the length of the audio");
        }
    }

    /// <summary>The name a tag has once the spellings of the containers are one: "MUSICBRAINZ_ALBUMID" and "MusicBrainz Album Id" alike.</summary>
    private static string Reduced(string key) =>
        key[(key.LastIndexOf(':') + 1)..].Replace("_", "", StringComparison.Ordinal).Replace(" ", "", StringComparison.Ordinal).ToLowerInvariant();

    private static List<string> Split(string? values) =>
        (values ?? "").Split(TagPlanner.ValueSeparator).Select(value => value.Replace("\0", "", StringComparison.Ordinal).Trim()).Where(value => value.Length > 0).ToList();

    private static List<string> Number(int? number) => number is > 0 ? [number.Value.ToString(CultureInfo.InvariantCulture)] : [];

    private static List<string> DateOf(DateTime? date) =>
        date is not { Year: > 1 } day
            ? []
            : [day is { Month: 1, Day: 1 } ? day.Year.ToString("0000", CultureInfo.InvariantCulture) : day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)];

    internal sealed record Reading(TagSet Fields, Dictionary<string, string> Carried, int Pictures, TimeSpan Duration);
}
