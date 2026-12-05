namespace Fonoteca.Library.Scan;

/// <summary>
/// Told when a scan finds an album's folder moved or its title changed, which gives it a new id, so
/// that what is kept about it can follow.
/// </summary>
public interface IAlbumMoves
{
    Task AlbumMovedAsync(string oldId, string newId, CancellationToken cancellationToken);
}
