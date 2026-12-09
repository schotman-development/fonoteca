namespace Fonoteca.Library.Browsing;

/// <summary>The library asked by MusicBrainz recording id, for what is kept elsewhere under one.</summary>
public interface ILibraryRecordings
{
    /// <summary>
    /// The song holding each recording, by recording id as lower-case text: where several do, the one
    /// added first. A recording the library does not hold is left out.
    /// </summary>
    Task<IReadOnlyDictionary<string, RecordedSong>> FindSongsAsync(
        IReadOnlyList<string> recordingIds,
        CancellationToken cancellationToken);

    /// <summary>
    /// The id of the artist holding each MusicBrainz artist id, by that id as lower-case text. An id the
    /// library does not hold, or holds only in folders outside the scope, is left out.
    /// </summary>
    Task<IReadOnlyDictionary<string, string>> FindArtistIdsAsync(
        IReadOnlyList<string> musicBrainzIds,
        MusicScope scope,
        CancellationToken cancellationToken);
}

public sealed record RecordedSong(string SongId, string? AlbumId);
