using Fonoteca.Library.Index;
using Fonoteca.Library.Scan;

namespace Fonoteca.Library.Identify;

/// <summary>What one folder's files say, read once and shared by the question and the filing.</summary>
internal sealed record FolderFiles(IReadOnlyList<FolderFile> Files, TaggedFacts Tagged, bool HasMusicBrainzId, TimeSpan? Duration)
{
    /// <summary>The files in folder order: disc, then track, then path.</summary>
    public static FolderFiles Of(IEnumerable<SongRow> songs)
    {
        var ordered = songs.OrderBy(song => song.Disc).ThenBy(song => song.Track).ThenBy(song => song.Path, StringComparer.Ordinal).ToList();
        var files = ordered
            .Select(song => new FolderFile(
                song.Key,
                song.Facts.Title ?? System.IO.Path.GetFileNameWithoutExtension(song.Path),
                song.Facts.Duration,
                song.Disc,
                song.Track))
            .ToList();
        var tagged = new TaggedFacts(
            Common(ordered.Select(song => Blank(song.Facts.Album))),
            Common(ordered.Select(song => Blank(song.Facts.AlbumArtist) ?? Blank(song.Facts.Artist))),
            Common(ordered.Select(song => song.Year)),
            Common(ordered.Select(song => song.Disc > 0 ? song.Disc : (int?)null)));
        var known = ordered.Select(song => song.Facts.Duration).OfType<TimeSpan>().ToList();
        return new(files, tagged, ordered.Any(song => !string.IsNullOrEmpty(song.Facts.ReleaseId)), known.Count == 0 ? null : known.Aggregate((total, each) => total + each));
    }

    private static string? Blank(string? text) => string.IsNullOrWhiteSpace(text) ? null : text;

    /// <summary>What most files say, the first said on a tie; null where none says anything.</summary>
    private static T? Common<T>(IEnumerable<T?> values) =>
        values.Where(value => value is not null).GroupBy(value => value).OrderByDescending(group => group.Count()).Select(group => group.Key).FirstOrDefault();
}
