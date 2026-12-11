using Fonoteca.Library.Scan;

namespace Fonoteca.Library.Duplicates;

/// <param name="Id">The file's key.</param>
/// <param name="AlbumKey">The album tag, folded: a song on its album and again on a best-of is two records.</param>
internal sealed record CopyFound(
    string Id,
    int RootId,
    string Path,
    string RecordingId,
    string AlbumKey,
    string Title,
    string? Artist,
    string? Album,
    string Format,
    long Size,
    TimeSpan? Duration);

internal sealed record CopiesHeld(string Id, string Title, IReadOnlyList<CopyFound> Copies)
{
    /// <summary>What a person's answer was given about: the answer stands only while the copies are these.</summary>
    public string Basis => string.Join('|', Copies.Select(copy => copy.Id).Order(StringComparer.Ordinal));
}

/// <summary>
/// The same recording of the same album held in more than one album folder. A recording with no
/// MusicBrainz id is never one: nothing says two files with a title in common are the same recording.
/// </summary>
internal static class DuplicateRule
{
    public static IReadOnlyList<CopiesHeld> Groups(IEnumerable<CopyFound> found) =>
        [.. found
            .GroupBy(copy => (copy.RecordingId, copy.AlbumKey))
            .Where(group => group.Select(AlbumFolder).Distinct().Count() > 1)
            .Select(group => new CopiesHeld(
                Text.Hash(group.Key.RecordingId, group.Key.AlbumKey),
                group.First().Title,
                [.. group.OrderBy(copy => copy.RootId).ThenBy(copy => copy.Path, StringComparer.Ordinal)]))];

    /// <summary>A disc's subfolder is the album's folder, as everywhere else in the library.</summary>
    private static (int RootId, string Folder) AlbumFolder(CopyFound copy) =>
        (copy.RootId, LibraryPath.AlbumDirectoryOf(LibraryPath.ParentOf(copy.Path)));
}
