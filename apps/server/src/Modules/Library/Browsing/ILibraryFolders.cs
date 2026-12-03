namespace Fonoteca.Library.Browsing;

/// <summary>The library as its files lie on disk.</summary>
public interface ILibraryFolders
{
    Task<IReadOnlyList<MusicRoot>> GetRootsAsync(CancellationToken cancellationToken);

    /// <summary>When anything in the library last changed.</summary>
    Task<DateTimeOffset> GetLastChangedAsync(CancellationToken cancellationToken);

    /// <summary>What lies directly in the roots of the scope.</summary>
    Task<FolderContents> GetRootContentsAsync(MusicScope scope, CancellationToken cancellationToken);

    Task<FolderListing?> FindFolderAsync(string folderId, MusicScope scope, CancellationToken cancellationToken);
}
