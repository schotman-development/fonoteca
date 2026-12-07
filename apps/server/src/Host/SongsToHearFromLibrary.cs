using Fonoteca.Library.Similarity;
using Fonoteca.Similarity;

namespace Fonoteca.Host;

/// <summary>Gives Similarity the songs the library holds: modules do not reference each other.</summary>
internal sealed class SongsToHearFromLibrary(ILibraryAudio audio) : ISongsToHear
{
    public async Task<IReadOnlyList<SongToHear>> NextAsync(
        string? afterSongId,
        int count,
        CancellationToken cancellationToken) =>
        (await audio.GetSongFilesAsync(afterSongId, count, cancellationToken).ConfigureAwait(false))
        .Select(file => new SongToHear(file.SongId, file.Path))
        .ToList();
}
