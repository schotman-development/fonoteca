namespace Fonoteca.Library.Browsing;

/// <summary>A directory the server was told to keep music in.</summary>
public sealed record MusicRoot(int Id, string Name);

/// <summary>A directory under a root. <see cref="ParentId"/> is null directly under the root.</summary>
public sealed record Folder
{
    public required string Id { get; init; }
    public string? ParentId { get; init; }
    public required string Name { get; init; }
    public required DateTimeOffset Added { get; init; }
    public bool HasCover { get; init; }
}

public sealed record FolderContents(IReadOnlyList<Folder> Folders, IReadOnlyList<Song> Songs);

public sealed record FolderListing(Folder Folder, FolderContents Contents);
