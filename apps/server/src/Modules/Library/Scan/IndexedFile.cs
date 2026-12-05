namespace Fonoteca.Library.Scan;

/// <summary>One audio file as the scan found it. <see cref="Path"/> is under the root.</summary>
internal sealed record IndexedFile(
    int RootId,
    string Path,
    long Size,
    DateTimeOffset Modified,
    DateTimeOffset Added,
    FileFacts Facts)
{
    /// <summary>The directory the file is in, "" for the root.</summary>
    public string Directory => LibraryPath.ParentOf(Path);

    public string SongId => "so-" + Facts.AudioHash;
}
