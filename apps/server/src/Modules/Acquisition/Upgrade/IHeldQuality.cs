namespace Fonoteca.Acquisition.Upgrade;

/// <summary>Lowest first. What the library measured of an album, which a provider's offer is ranked against.</summary>
public enum HeldTier
{
    Lossy,
    CdQuality,
    HiRes,
}

/// <summary>
/// The library's measured quality of the albums it holds, told to Acquisition by the host: modules do
/// not reference each other. What is measured is the files', never a claim.
/// </summary>
public interface IHeldQuality
{
    /// <summary>The albums whose worst file is below hi-res: the ones something better could replace.</summary>
    Task<IReadOnlyList<string>> GetAlbumIdsBelowHiResAsync(CancellationToken cancellationToken);

    /// <summary>Each of these albums the library still holds, without its songs.</summary>
    Task<IReadOnlyList<HeldAlbum>> FindAsync(IReadOnlyCollection<string> albumIds, CancellationToken cancellationToken);

    Task<IReadOnlyList<HeldSong>> GetSongsAsync(string albumId, CancellationToken cancellationToken);

    /// <summary>The library's album for the songs under a folder of a music root; null where it has none yet.</summary>
    Task<string?> FindAlbumIdInFolderAsync(int rootId, string folder, CancellationToken cancellationToken);
}

/// <param name="Format">One line for a person, e.g. <c>FLAC 16/44.1</c>; the words an offer's format is told in.</param>
/// <param name="Tier">The worst of the album's files.</param>
public sealed record HeldAlbum(string AlbumId, string? Artist, string Title, int? Year, string Format, HeldTier Tier, int SongCount);

/// <param name="Path">Under the music root, with forward slashes.</param>
public sealed record HeldSong(string Title, int? Disc, int? Track, int RootId, string Path);
