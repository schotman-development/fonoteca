namespace Fonoteca.Similarity;

/// <summary>The songs there are to listen to, which the host takes from the library.</summary>
public interface ISongsToHear
{
    /// <summary>Up to <paramref name="count"/> songs after this id in ordinal order, with a file of each.</summary>
    Task<IReadOnlyList<SongToHear>> NextAsync(string? afterSongId, int count, CancellationToken cancellationToken);
}

public sealed record SongToHear(string SongId, string Path);

/// <summary>Songs ranked by how alike they sound.</summary>
public interface ISonicVectors
{
    /// <summary>
    /// The songs nearest this one, the nearest first, among those named where any are. Null where this
    /// song has not been listened to.
    /// </summary>
    Task<IReadOnlyList<Neighbour>?> NearestAsync(
        string songId,
        int count,
        IReadOnlySet<string>? among,
        CancellationToken cancellationToken);

    /// <summary>
    /// The songs nearest the middle of the given songs' vectors, the nearest first, those given
    /// included unless <paramref name="leavingOut"/> says so. Empty where none of them has been listened to.
    /// </summary>
    Task<IReadOnlyList<Neighbour>> NearestToMiddleAsync(
        IReadOnlyCollection<string> songIds,
        int count,
        IReadOnlySet<string>? among,
        bool leavingOut,
        CancellationToken cancellationToken);

    /// <summary>
    /// Up to <paramref name="count"/> songs from one to the other, both ends included, at even steps
    /// along the line between their vectors. Null where either has not been listened to.
    /// </summary>
    Task<IReadOnlyList<Neighbour>?> PathAsync(
        string startSongId,
        string endSongId,
        int count,
        IReadOnlySet<string>? among,
        CancellationToken cancellationToken);
}

/// <summary><see cref="Similarity"/> is the cosine of the two vectors, clamped to 0 to 1.</summary>
public sealed record Neighbour(string SongId, double Similarity);

/// <summary>The listening itself, started by the host.</summary>
public interface ISonicListening
{
    /// <summary>Asks for the songs without a vector to be listened to; never waits for it.</summary>
    void Wake();

    /// <summary>Listens whenever woken, until stopped.</summary>
    Task RunAsync(CancellationToken cancellationToken);
}
