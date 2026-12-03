namespace Fonoteca.Library.Browsing;

/// <summary>The library as its files lie on disk.</summary>
public interface ILibraryFolders
{
    Task<IReadOnlyList<MusicRoot>> GetRootsAsync(CancellationToken cancellationToken);

    /// <summary>When anything in the library last changed.</summary>
    Task<DateTimeOffset> GetLastChangedAsync(CancellationToken cancellationToken);

    /// <summary>
    /// What lies directly in one root, or in all of them where <paramref name="rootId"/> is null.
    /// A given id is one <see cref="GetRootsAsync"/> names.
    /// </summary>
    Task<FolderContents> GetRootContentsAsync(int? rootId, CancellationToken cancellationToken);

    Task<FolderListing?> FindFolderAsync(string folderId, CancellationToken cancellationToken);
}
