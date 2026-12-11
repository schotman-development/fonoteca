using Fonoteca.Library.Browsing;

namespace Fonoteca.Library.Catalogue;

/// <summary>
/// One thing in a folder. <see cref="Id"/> is a folder's or a song's, null for what the catalogue does not
/// hold; <see cref="Catalogue"/> says what the catalogue makes of it. A folder that is one album's own names
/// it in <see cref="AlbumId"/>.
/// </summary>
public sealed record FileEntry
{
    public required string Name { get; init; }
    public required FileEntryKind Kind { get; init; }
    public string? Id { get; init; }
    public string? Catalogue { get; init; }
    public long? Size { get; init; }
    public DateTimeOffset? Modified { get; init; }
    public string? AlbumId { get; init; }
}

public sealed record FolderCrumb(string Id, string Name);

/// <summary>
/// A folder as it lies on disk, with what the catalogue says each entry is. A null <see cref="Id"/> is the
/// music roots themselves, whose <see cref="Entries"/> are the folders directly under them.
/// <see cref="IsOnDisk"/> is false where the folder is gone or its root is not mounted, and then only what the
/// index holds is listed.
/// </summary>
public sealed record FolderPage(
    string? Id,
    string Name,
    string? Path,
    IReadOnlyList<FolderCrumb> Crumbs,
    bool IsOnDisk,
    IReadOnlyList<FileEntry> Entries);

/// <summary>One file the library holds, as the file inspector shows it.</summary>
public sealed record FileRecord
{
    public required string Id { get; init; }
    public required string Title { get; init; }
    public string? Artist { get; init; }
    public string? Album { get; init; }
    public string? AlbumId { get; init; }
    public string? AlbumArtist { get; init; }
    public int? Disc { get; init; }
    public int? Track { get; init; }
    public IReadOnlyList<string> Genres { get; init; } = [];
    public string? Codec { get; init; }
    public required string Format { get; init; }
    public int? BitDepth { get; init; }
    public int? SamplingRate { get; init; }
    public required long Size { get; init; }
    public TimeSpan? Duration { get; init; }
    public required string FileName { get; init; }
    public required string Path { get; init; }
    public string? FolderId { get; init; }
    public string? RecordingId { get; init; }
    public required bool HasCover { get; init; }
}
