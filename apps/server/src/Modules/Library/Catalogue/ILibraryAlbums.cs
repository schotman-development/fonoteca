using Fonoteca.Library.Browsing;

namespace Fonoteca.Library.Catalogue;

/// <summary>The albums as the admin screens list and open them, within a <see cref="MusicScope"/>.</summary>
public interface ILibraryAlbums
{
    /// <summary>
    /// Albums, and the folders of songs no album tag names, by a text, a health check or a status. A health
    /// check asks about albums only; the status <see cref="AlbumStatus.Unidentified"/> about folders only.
    /// </summary>
    Task<Page<AlbumListEntry>> GetListAsync(AlbumListQuery query, CancellationToken cancellationToken);

    /// <summary>Null where the caller may see no such album; a folder's id is no album's.</summary>
    Task<AlbumRecord?> FindAsync(string albumId, MusicScope scope, CancellationToken cancellationToken);
}
