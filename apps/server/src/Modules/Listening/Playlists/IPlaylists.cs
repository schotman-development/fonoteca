namespace Fonoteca.Listening.Playlists;

/// <summary>
/// The playlists of every account, kept as given: <see cref="PlaylistAccess"/> says who may see and
/// change one. Songs are not checked, since the library may lose one a playlist still names.
/// </summary>
public interface IPlaylists
{
    /// <summary>Every account's, in the order a person should see them.</summary>
    Task<IReadOnlyList<SavedPlaylist>> GetAllAsync(CancellationToken cancellationToken);

    Task<SavedPlaylist?> FindAsync(string playlistId, CancellationToken cancellationToken);

    /// <summary>A new, private playlist.</summary>
    Task<SavedPlaylist> AddAsync(
        string owner,
        string name,
        IReadOnlyList<string> songIds,
        CancellationToken cancellationToken);

    /// <summary>
    /// Replaces the playlist of the same id and stamps <see cref="SavedPlaylist.Changed"/>. The
    /// last save wins: two changes at once can lose one of them.
    /// </summary>
    Task SaveAsync(SavedPlaylist playlist, CancellationToken cancellationToken);

    Task DeleteAsync(string playlistId, CancellationToken cancellationToken);
}

public sealed record SavedPlaylist
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Owner { get; init; }
    public required IReadOnlyList<string> SongIds { get; init; }
    public required DateTimeOffset Created { get; init; }
    public required DateTimeOffset Changed { get; init; }
    public string Comment { get; init; } = string.Empty;
    public bool IsPublic { get; init; }
}
