using Fonoteca.Listening.Playlists;

namespace Fonoteca.OpenSubsonic.Tests;

/// <summary>Playlists in a list, stamped one minute apart.</summary>
internal sealed class SamplePlaylists : IPlaylists
{
    public static readonly DateTimeOffset Start = new(2026, 3, 1, 0, 0, 0, TimeSpan.Zero);

    private int _writes;

    private int _added;

    public List<SavedPlaylist> All { get; } = [];

    public Task<IReadOnlyList<SavedPlaylist>> GetAllAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<SavedPlaylist>>(All.ToList());

    public Task<SavedPlaylist?> FindAsync(string playlistId, CancellationToken cancellationToken) =>
        Task.FromResult(All.SingleOrDefault(playlist => playlist.Id == playlistId));

    public Task<SavedPlaylist> AddAsync(
        string owner,
        string name,
        IReadOnlyList<string> songIds,
        CancellationToken cancellationToken)
    {
        var now = Tick();
        var playlist = new SavedPlaylist
        {
            Id = $"pl-{++_added}",
            Owner = owner,
            Name = name,
            SongIds = songIds,
            Created = now,
            Changed = now,
        };
        All.Add(playlist);
        return Task.FromResult(playlist);
    }

    public async Task<SavedPlaylist?> ChangeAsync(
        string playlistId,
        Func<SavedPlaylist, Task<SavedPlaylist>> change,
        CancellationToken cancellationToken)
    {
        var at = All.FindIndex(saved => saved.Id == playlistId);
        if (at < 0)
        {
            return null;
        }

        var changed = (await change(All[at])) with { Changed = Tick() };
        All[at] = changed;
        return changed;
    }

    public Task DeleteAsync(string playlistId, CancellationToken cancellationToken)
    {
        All.RemoveAll(playlist => playlist.Id == playlistId);
        return Task.CompletedTask;
    }

    private DateTimeOffset Tick() => Start.AddMinutes(_writes++);
}
