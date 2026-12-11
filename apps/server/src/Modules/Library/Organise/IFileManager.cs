using Fonoteca.Library.Browsing;

namespace Fonoteca.Library.Organise;

public enum ManageRefusal
{
    /// <summary>The name is not one a file can have, or an audio file's extension would change.</summary>
    InvalidName,

    /// <summary>Nothing of that name is in the folder, or the folder is not on disk.</summary>
    NotOnDisk,

    /// <summary>Something is already at the destination.</summary>
    Exists,

    /// <summary>The folder or its path lies behind a link, which can lead anywhere on the disk.</summary>
    Linked,

    /// <summary>No trash folder is set.</summary>
    NoTrash,

    /// <summary>The disk would not do it: a folder cannot be moved to another disk, or the file was not whole.</summary>
    Failed,
}

public sealed class FileManagerRefusedException(ManageRefusal refusal, string reason) : Exception(reason)
{
    public ManageRefusal Refusal { get; } = refusal;
}

/// <param name="EntryId">The history entry that can undo it.</param>
/// <param name="Path">Where the thing is now, under its root; null for what went to the trash.</param>
public sealed record ManagedChange(long EntryId, string Sentence, string? Path);

/// <summary>
/// The file manager's acts, each on one named entry of a folder or on the folder itself (no name). Every act
/// is a click on a thing the person can see and goes to the history, so none is gated by the file write
/// switch: that guards the passes that rewrite a library unattended. A refusal is
/// <see cref="FileManagerRefusedException"/>; null is a folder the scope does not hold.
/// </summary>
public interface IFileManager
{
    Task<ManagedChange?> RenameAsync(string folderId, string? name, string newName, string by, MusicScope scope, CancellationToken cancellationToken);

    /// <summary>A move to the trash, never a delete.</summary>
    Task<ManagedChange?> TrashAsync(string folderId, string? name, string by, MusicScope scope, CancellationToken cancellationToken);

    /// <summary>The body written beside the folder's files and put in place whole; a name already there is refused.</summary>
    /// <param name="expectedLength">What the client says it sends; a body of another length is not kept.</param>
    Task<ManagedChange?> UploadAsync(string folderId, string name, Stream body, long? expectedLength, string by, MusicScope scope, CancellationToken cancellationToken);
}
