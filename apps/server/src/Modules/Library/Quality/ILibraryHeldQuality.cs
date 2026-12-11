using Fonoteca.Library.Browsing;

namespace Fonoteca.Library.Quality;

/// <summary>
/// What the library measured of the albums it holds, for whoever weighs them against what is on offer
/// elsewhere. Quality is read from the files' codec, depth and rate, never from a claim.
/// </summary>
public interface ILibraryHeldQuality
{
    /// <summary>The albums whose worst file is below hi-res: the ones something better could replace.</summary>
    Task<IReadOnlyList<string>> GetAlbumIdsBelowHiResAsync(MusicScope scope, CancellationToken cancellationToken);

    /// <summary>Each album asked for that the scope holds, without its songs.</summary>
    Task<IReadOnlyList<HeldAlbumQuality>> FindAsync(IReadOnlyCollection<string> albumIds, MusicScope scope, CancellationToken cancellationToken);

    /// <summary>The files of one album, empty where the scope holds none.</summary>
    Task<IReadOnlyList<HeldSong>> GetSongsAsync(string albumId, MusicScope scope, CancellationToken cancellationToken);

    /// <summary>The album the songs under a folder of a root are filed as; null where there is none yet.</summary>
    Task<string?> FindAlbumIdInFolderAsync(int rootId, string folder, MusicScope scope, CancellationToken cancellationToken);
}

/// <param name="Format">One line as <see cref="AlbumFormat"/> tells it, e.g. <c>FLAC 16/44.1</c>.</param>
/// <param name="Quality">The worst of the album's files.</param>
public sealed record HeldAlbumQuality(
    string AlbumId,
    string? Artist,
    string Title,
    int? Year,
    string Format,
    QualityClass Quality,
    int SongCount);

/// <param name="Path">Under the root, with forward slashes.</param>
/// <param name="Disc">Null where the file states none.</param>
public sealed record HeldSong(string SongId, string Title, int? Disc, int? Track, int RootId, string Path);
