using Fonoteca.Library.Browsing;

namespace Fonoteca.Library.Similarity;

/// <summary>The audio the library holds, for what is worked out from it elsewhere.</summary>
public interface ILibraryAudio
{
    /// <summary>
    /// Up to <paramref name="count"/> songs whose id follows <paramref name="afterSongId"/> (null for
    /// the start), in ordinal order of id, each with the full path of one of its files.
    /// </summary>
    Task<IReadOnlyList<SongFile>> GetSongFilesAsync(
        string? afterSongId,
        int count,
        CancellationToken cancellationToken);

    /// <summary>The ids of the songs within the scope.</summary>
    Task<IReadOnlySet<string>> GetSongIdsAsync(MusicScope scope, CancellationToken cancellationToken);
}

public sealed record SongFile(string SongId, string Path);
