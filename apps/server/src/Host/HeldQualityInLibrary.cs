using Fonoteca.Acquisition.Upgrade;
using Fonoteca.Library.Browsing;
using Fonoteca.Library.Quality;

namespace Fonoteca.Host;

/// <summary>
/// What the library measured of the albums it holds, as Acquisition weighs offers against it: modules
/// do not reference each other, so this is where the two vocabularies meet.
/// </summary>
internal sealed class HeldQualityInLibrary(ILibraryHeldQuality library) : IHeldQuality
{
    public Task<IReadOnlyList<string>> GetAlbumIdsBelowHiResAsync(CancellationToken cancellationToken) =>
        library.GetAlbumIdsBelowHiResAsync(MusicScope.Everything, cancellationToken);

    public async Task<IReadOnlyList<HeldAlbum>> FindAsync(IReadOnlyCollection<string> albumIds, CancellationToken cancellationToken) =>
        [.. (await library.FindAsync(albumIds, MusicScope.Everything, cancellationToken).ConfigureAwait(false))
            .Select(album => new HeldAlbum(album.AlbumId, album.Artist, album.Title, album.Year, album.Format, TierOf(album.Quality), album.SongCount))];

    public async Task<IReadOnlyList<Fonoteca.Acquisition.Upgrade.HeldSong>> GetSongsAsync(string albumId, CancellationToken cancellationToken) =>
        [.. (await library.GetSongsAsync(albumId, MusicScope.Everything, cancellationToken).ConfigureAwait(false))
            .Select(song => new Fonoteca.Acquisition.Upgrade.HeldSong(song.Title, song.Disc, song.Track, song.RootId, song.Path))];

    public Task<string?> FindAlbumIdInFolderAsync(int rootId, string folder, CancellationToken cancellationToken) =>
        library.FindAlbumIdInFolderAsync(rootId, folder, MusicScope.Everything, cancellationToken);

    private static HeldTier TierOf(QualityClass quality) =>
        quality switch
        {
            QualityClass.HiRes => HeldTier.HiRes,
            QualityClass.CdQuality => HeldTier.CdQuality,
            _ => HeldTier.Lossy,
        };
}
