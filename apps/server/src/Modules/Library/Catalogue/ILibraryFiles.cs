using Fonoteca.Library.Browsing;

namespace Fonoteca.Library.Catalogue;

/// <summary>The library as its files lie on disk, for the file manager.</summary>
public interface ILibraryFiles
{
    /// <summary>A folder by its id, or the roots' own contents for none. Null where the caller may see no such folder.</summary>
    Task<FolderPage?> FindFolderAsync(string? folderId, MusicScope scope, CancellationToken cancellationToken);

    /// <summary>A song's first copy within the scope. Null where there is none.</summary>
    Task<FileRecord?> FindFileAsync(string songId, MusicScope scope, CancellationToken cancellationToken);
}
