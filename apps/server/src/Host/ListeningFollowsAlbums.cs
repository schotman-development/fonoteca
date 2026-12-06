using Fonoteca.Library.Scan;
using Fonoteca.Listening.Albums;

namespace Fonoteca.Host;

/// <summary>Carries what is kept about an album to its new id: modules do not reference each other.</summary>
internal sealed class ListeningFollowsAlbums(IAlbumRenames renames) : IAlbumMoves
{
    public Task AlbumMovedAsync(string oldId, string newId, CancellationToken cancellationToken) =>
        renames.RenameAsync(oldId, newId, cancellationToken);
}
