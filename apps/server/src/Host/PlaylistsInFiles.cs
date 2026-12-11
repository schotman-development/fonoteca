using Fonoteca.Library.Browsing;
using Fonoteca.Library.Playlists;
using Fonoteca.Listening.Playlists;

namespace Fonoteca.Host;

/// <summary>
/// The playlists OpenSubsonic reads and writes, which are the Library's m3u8 files: modules do not
/// reference each other, so this is where Listening's vocabulary meets the files'. A line is a song id,
/// or <c>missing:</c> and the line where the library holds none, which a client never sees and a change
/// keeps. A playlist made here is private to its account; one no account made has no owner and
/// belongs to everybody.
/// </summary>
internal sealed class PlaylistsInFiles(ILibraryPlaylists library) : IPlaylists
{
    public async Task<IReadOnlyList<SavedPlaylist>> GetAllAsync(CancellationToken cancellationToken) =>
        [.. (await library.GetAllAsync(MusicScope.Everything, cancellationToken).ConfigureAwait(false)).Select(Saved)];

    public async Task<SavedPlaylist?> FindAsync(string playlistId, CancellationToken cancellationToken) =>
        await library.FindAsync(playlistId, MusicScope.Everything, cancellationToken).ConfigureAwait(false) is { } record
            ? Saved(record)
            : null;

    public async Task<SavedPlaylist> AddAsync(string owner, string name, IReadOnlyList<string> songIds, CancellationToken cancellationToken)
    {
        var created = await library.CreateAsync(name, owner, isPrivate: true, cancellationToken).ConfigureAwait(false);
        if (songIds.Count == 0)
        {
            return Saved(created);
        }

        var filled = await library.ChangeAsync(
            created.Summary.Id,
            MusicScope.Everything,
            _ => Task.FromResult(new PlaylistChange { Keys = songIds }),
            cancellationToken).ConfigureAwait(false);
        return Saved(filled ?? created);
    }

    public async Task<SavedPlaylist?> ChangeAsync(
        string playlistId,
        Func<SavedPlaylist, Task<SavedPlaylist>> change,
        CancellationToken cancellationToken) =>
        await library.ChangeAsync(playlistId, MusicScope.Everything, async record =>
        {
            var current = Saved(record);
            var changed = await change(current).ConfigureAwait(false);
            return new PlaylistChange
            {
                Name = changed.Name == current.Name ? null : changed.Name,
                Comment = changed.Comment == current.Comment ? null : changed.Comment,
                IsPublic = changed.IsPublic == current.IsPublic ? null : changed.IsPublic,

                // A smart playlist's songs are its rules'; a change that leaves them alone must not be refused for them.
                Keys = changed.SongIds.SequenceEqual(current.SongIds) ? null : changed.SongIds,
            };
        }, cancellationToken).ConfigureAwait(false) is { } record
            ? Saved(record)
            : null;

    public Task DeleteAsync(string playlistId, CancellationToken cancellationToken) =>
        library.DeleteAsync(playlistId, cancellationToken);

    private static SavedPlaylist Saved(PlaylistRecord record) => new()
    {
        Id = record.Summary.Id,
        Name = record.Summary.Name,
        Owner = record.Summary.Owner ?? string.Empty,
        SongIds = [.. record.Lines.Select(line => line.Key)],
        Created = record.Summary.Created,
        Changed = record.Summary.Changed,
        Comment = record.Summary.Comment ?? string.Empty,
        IsPublic = record.Summary.IsPublic,
    };
}
