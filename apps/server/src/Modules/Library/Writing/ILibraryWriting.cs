using Fonoteca.Library.Browsing;
using Fonoteca.Library.Organise;

namespace Fonoteca.Library.Writing;

/// <param name="Album">Set on every file of the album.</param>
/// <param name="Files">By song id: what only that file changes, over the album's.</param>
public sealed record AlbumEdit(TagSet Album, IReadOnlyDictionary<string, TagSet> Files);

public enum WriteOutcome
{
    /// <summary>At least one file was changed.</summary>
    Written,

    /// <summary>Writes are off: the plan is recorded in the history and no file moved.</summary>
    DryRun,

    /// <summary>Every file already says what was asked.</summary>
    NothingToDo,
}

public sealed record FileRefusal(string SongId, string Reason);

/// <param name="Plan">What was changed, or would have been; without the files that were refused.</param>
/// <param name="EntryId">The history entry, null where nothing was recorded.</param>
public sealed record TagWriteResult(WriteOutcome Outcome, TagPlan Plan, IReadOnlyList<FileRefusal> Refused, long? EntryId);

/// <summary>A tag edit that no file could take: the text says why, for a person.</summary>
public sealed class TagEditRefusedException(string reason) : Exception(reason);

public sealed record UndoStop(long EntryId, string Reason);

/// <param name="Undone">The entries stepped back, newest first. Entries are stepped back in that order and the first that cannot be is <paramref name="Stopped"/>: the older ones stay.</param>
public sealed record UndoResult(IReadOnlyList<long> Undone, UndoStop? Stopped);

/// <summary>
/// Changing tags in the files: one planner says what changes, one writer changes it (a dry run where the
/// server may not change files), one journal remembers it. Files are named by song id and a song's first copy
/// within the scope is the one acted on.
/// </summary>
public interface ILibraryWriting
{
    /// <summary>What the edit would change. Null where the scope holds no such song.</summary>
    /// <exception cref="TagEditRefusedException">The edit is not one a file can take.</exception>
    Task<TagPlan?> PlanFileAsync(string songId, TagSet edit, MusicScope scope, CancellationToken cancellationToken);

    /// <summary>What the edit would change in the album's files. Null where the scope holds no such album.</summary>
    /// <exception cref="TagEditRefusedException">The edit is not one a file can take, or names a file the album lacks.</exception>
    Task<TagPlan?> PlanAlbumAsync(string albumId, AlbumEdit edit, MusicScope scope, CancellationToken cancellationToken);

    /// <summary>Writes the edit. Null where the scope holds no such song.</summary>
    /// <exception cref="TagEditRefusedException">As <see cref="PlanFileAsync"/>.</exception>
    Task<TagWriteResult?> WriteFileAsync(string songId, TagSet edit, string by, MusicScope scope, CancellationToken cancellationToken);

    /// <summary>Writes the edit to the album's files. Null where the scope holds no such album.</summary>
    /// <exception cref="TagEditRefusedException">As <see cref="PlanAlbumAsync"/>.</exception>
    Task<TagWriteResult?> WriteAlbumAsync(string albumId, AlbumEdit edit, string by, MusicScope scope, CancellationToken cancellationToken);

    /// <summary>Everything that happened to the album's files, newest first. Null where the scope holds no such album.</summary>
    Task<IReadOnlyList<HistoryEntry>?> GetHistoryAsync(string albumId, MusicScope scope, CancellationToken cancellationToken);

    /// <summary>
    /// Steps back the entry and every later one of the album's history. Null where the scope holds no such album
    /// or the entry is not in its history.
    /// </summary>
    Task<UndoResult?> UndoAsync(string albumId, long entryId, MusicScope scope, CancellationToken cancellationToken);
}

/// <param name="FileKey">The index's key for the file, which is how the folder's files are named where an answer is kept.</param>
public sealed record FileTagging(string FileKey, TagSet Edit);

/// <param name="ToFolder">Where the whole folder goes under its root; null leaves it where it is.</param>
public sealed record FolderFiling(string FolderId, string? ToFolder, IReadOnlyList<FileTagging> Files);

/// <param name="MovedTo">The folder's new place; null where it did not move, as when writes are off.</param>
public sealed record FilingWriteResult(TagWriteResult Tags, string? MovedTo);

/// <summary>Carries out a filing of a folder: its files' tags by the same planner, then the folder to its place.</summary>
public interface IFolderFiling
{
    /// <exception cref="TagEditRefusedException">A tag asked is not one a file can take.</exception>
    /// <exception cref="FileManagerRefusedException">The folder's new place is taken or not allowed.</exception>
    Task<FilingWriteResult?> WriteFilingAsync(FolderFiling filing, CancellationToken cancellationToken);
}
