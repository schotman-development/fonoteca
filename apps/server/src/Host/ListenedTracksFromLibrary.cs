using Fonoteca.Library.Browsing;
using Fonoteca.Library.Lists;
using Fonoteca.Listening.ListenBrainz;

namespace Fonoteca.Host;

/// <summary>Tells Listening what the library knows of a song: modules do not reference each other.</summary>
internal sealed class ListenedTracksFromLibrary(ILibraryLists lists, ILibraryRecordings recordings) : IListenedTracks
{
    public async Task<IReadOnlyDictionary<string, ListenedTrack>> FindTracksAsync(
        IReadOnlyList<string> songIds,
        CancellationToken cancellationToken) =>
        (await lists.FindSongsAsync(songIds, MusicScope.Everything, cancellationToken).ConfigureAwait(false))
        .ToDictionary(
            song => song.Id,
            song => new ListenedTrack(song.Title, song.Artist, song.Album, song.MusicBrainzId, song.Duration));

    public async Task<IReadOnlyDictionary<string, ListenedSong>> FindSongsAsync(
        IReadOnlyList<string> recordingIds,
        CancellationToken cancellationToken) =>
        (await recordings.FindSongsAsync(recordingIds, cancellationToken).ConfigureAwait(false))
        .ToDictionary(found => found.Key, found => new ListenedSong(found.Value.SongId, found.Value.AlbumId));
}
