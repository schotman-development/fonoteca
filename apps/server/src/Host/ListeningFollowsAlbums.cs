using Fonoteca.Library.Scan;

namespace Fonoteca.Host;

/// <summary>Carries what is kept about an album to its new id: modules do not reference each other.</summary>
internal sealed class ListeningFollowsAlbums(StandInListening listening) : IAlbumMoves
{
    public Task AlbumMovedAsync(string oldId, string newId, CancellationToken cancellationToken)
    {
        listening.Rename(oldId, newId);
        return Task.CompletedTask;
    }
}
