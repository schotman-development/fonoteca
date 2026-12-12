using System.Globalization;
using System.Text.RegularExpressions;

namespace Fonoteca.Library.Writing;

/// <summary>
/// The one place that decides what a tag edit changes in a file and whether it may be asked at all.
/// A person's edit on the album screen and the filing of an unidentified folder both end here.
/// </summary>
public static partial class TagPlanner
{
    /// <summary>ATL joins several values with this, so a value cannot hold it.</summary>
    public const char ValueSeparator = '\u001f';

    private const int MostTextLength = 500;
    private const int MostValues = 20;
    private const int MostNumber = 9999;

    private static readonly HashSet<TagField> ManyValues = [TagField.Artist, TagField.AlbumArtist, TagField.Composer, TagField.Genre];

    /// <summary>Why the edit cannot be written, or null where it can.</summary>
    public static string? Refusal(TagSet edit)
    {
        foreach (var field in edit.Named)
        {
            var values = Normalised(field, edit.Get(field));
            if (values.Count > (ManyValues.Contains(field) ? MostValues : 1))
            {
                return $"{field} holds one value";
            }

            if (values.Any(value => value.Length > MostTextLength || value.Any(char.IsControl)))
            {
                return $"{field} is a text of at most {MostTextLength} characters, with no control characters";
            }

            if (values.Count == 1 && !IsFit(field, values[0]))
            {
                return field switch
                {
                    TagField.Track or TagField.Disc => $"{field} is a number from 1 to {MostNumber}",
                    TagField.Date => "Date is a year or a day, such as 2022 or 2022-05-17",
                    TagField.ReplayGainTrackGain => "ReplayGainTrackGain is a figure in decibels, such as -6.23 dB",
                    TagField.ReplayGainTrackPeak => "ReplayGainTrackPeak is an amplitude of 0 or more, such as 0.988553",
                    _ => $"{field} is not an id",
                };
            }
        }

        return null;
    }

    /// <summary>Each file's changes: only what differs from what it carries now. <paramref name="current"/> holds every file asked about.</summary>
    public static TagPlan Plan(
        IEnumerable<(string SongId, string Path, TagSet Current, TagSet Edit)> files) =>
        new([.. files
            .Select(file => new FilePlan(file.SongId, file.Path, ChangesOf(file.Current, file.Edit)))
            .Where(plan => plan.Changes.Count > 0)], []);

    /// <summary>Trimmed, with no blank and no repeat; an id in the one spelling the tags and MusicBrainz use.</summary>
    public static IReadOnlyList<string> Normalised(TagField field, IEnumerable<string> values) =>
        [.. values.Select(value => value.Trim())
            .Where(value => value.Length > 0)
            .Select(value => Spelled(field, value))
            .Distinct()];

    private static string Spelled(TagField field, string value) =>
        field switch
        {
            TagField.ReleaseId or TagField.RecordingId when Guid.TryParse(value, out var id) => id.ToString(),
            TagField.Date when value.Length == 10 && value.EndsWith("-01-01", StringComparison.Ordinal) => value[..4],
            _ => value,
        };

    private static List<FieldChange> ChangesOf(TagSet current, TagSet edit) =>
        [.. edit.Named
            .Order()
            .Select(field => new FieldChange(field, Normalised(field, current.Get(field)), Normalised(field, edit.Get(field))))
            .Where(change => !change.From.SequenceEqual(change.To, StringComparer.Ordinal))];

    private static bool IsFit(TagField field, string value) =>
        field switch
        {
            TagField.Track or TagField.Disc => int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
                && number is >= 1 and <= MostNumber,
            TagField.Date => IsDate(value),
            TagField.ReleaseId or TagField.RecordingId => Guid.TryParse(value, out _),
            TagField.ReplayGainTrackGain => Gain().IsMatch(value),
            TagField.ReplayGainTrackPeak => double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var peak) && peak >= 0,
            _ => true,
        };

    private static bool IsDate(string value) =>
        Year().IsMatch(value) && int.Parse(value, CultureInfo.InvariantCulture) > 0
        || DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _);

    [GeneratedRegex(@"^-?\d+(\.\d+)? dB$")]
    private static partial Regex Gain();

    [GeneratedRegex(@"^\d{4}$")]
    private static partial Regex Year();
}
