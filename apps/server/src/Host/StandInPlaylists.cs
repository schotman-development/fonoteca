using System.Collections.Concurrent;
using Fonoteca.Listening.Playlists;

namespace Fonoteca.Host;

/// <summary>Playlists kept until the host stops, so a client can try them before Listening stores any.</summary>
internal sealed class StandInPlaylists : IPlaylists
{
    private readonly ConcurrentDictionary<string, SavedPlaylist> _playlists = new();

    public Task<IReadOnlyList<SavedPlaylist>> GetAllAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<SavedPlaylist>>(
            _playlists.Values.OrderBy(playlist => playlist.Name, StringComparer.CurrentCultureIgnoreCase).ToList());

    public Task<SavedPlaylist?> FindAsync(string playlistId, CancellationToken cancellationToken) =>
        Task.FromResult(_playlists.GetValueOrDefault(playlistId));

    public Task<SavedPlaylist> AddAsync(
        string owner,
        string name,
        IReadOnlyList<string> songIds,
        CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var playlist = new SavedPlaylist
        {
            Id = $"pl-{Guid.CreateVersion7():n}",
            Owner = owner,
            Name = name,
            SongIds = songIds,
            Created = now,
            Changed = now,
        };
        _playlists[playlist.Id] = playlist;
        return Task.FromResult(playlist);
    }

    public Task SaveAsync(SavedPlaylist playlist, CancellationToken cancellationToken)
    {
        _playlists[playlist.Id] = playlist with { Changed = DateTimeOffset.UtcNow };
        return Task.CompletedTask;
    }

    /// <summary>Drops the playlists of an account.</summary>
    public void Forget(string owner)
    {
        foreach (var playlist in _playlists.Values.Where(playlist => playlist.Owner == owner))
        {
            _playlists.TryRemove(playlist.Id, out _);
        }
    }

    public Task DeleteAsync(string playlistId, CancellationToken cancellationToken)
    {
        _playlists.TryRemove(playlistId, out _);
        return Task.CompletedTask;
    }
}
