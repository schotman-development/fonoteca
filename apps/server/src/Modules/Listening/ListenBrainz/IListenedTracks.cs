namespace Fonoteca.Listening.ListenBrainz;

/// <summary>
/// What the library says about the songs listened to, which this module cannot ask for itself. The host
/// answers it.
/// </summary>
public interface IListenedTracks
{
    /// <summary>What to tell ListenBrainz of each song, by id. A song the library no longer holds is left out.</summary>
    Task<IReadOnlyDictionary<string, ListenedTrack>> FindTracksAsync(
        IReadOnlyList<string> songIds,
        CancellationToken cancellationToken);

    /// <summary>
    /// The song to count a recording's listens against, by recording id as lower-case text: one song for
    /// each. A recording the library does not hold is left out.
    /// </summary>
    Task<IReadOnlyDictionary<string, ListenedSong>> FindSongsAsync(
        IReadOnlyList<string> recordingIds,
        CancellationToken cancellationToken);
}

public sealed record ListenedTrack(
    string Title,
    string? Artist,
    string? Album,
    string? RecordingId,
    TimeSpan? Duration);

public sealed record ListenedSong(string SongId, string? AlbumId);
