using System.Linq.Expressions;
using Fonoteca.Listening.Storage;
using Microsoft.EntityFrameworkCore;

namespace Fonoteca.Listening.Playlists;

internal sealed class PlaylistStore(IDbContextFactory<ListeningDbContext> database, TimeProvider time) : IPlaylists
{
    private static readonly Expression<Func<PlaylistRow, SavedPlaylist>> AsSaved = row => new SavedPlaylist
    {
        Id = row.Id,
        Name = row.Name,
        Owner = row.Owner!.Username,
        SongIds = row.SongIds,
        Created = row.Created,
        Changed = row.Changed,
        Comment = row.Comment,
        IsPublic = row.IsPublic,
    };

    public async Task<IReadOnlyList<SavedPlaylist>> GetAllAsync(CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var playlists = await context.Playlists.Select(AsSaved).ToListAsync(cancellationToken).ConfigureAwait(false);
        return playlists.OrderBy(playlist => playlist.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    public async Task<SavedPlaylist?> FindAsync(string playlistId, CancellationToken cancellationToken)
    {
        if (Nul.In(playlistId))
        {
            return null;
        }

        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        return await context.Playlists
            .Where(playlist => playlist.Id == playlistId)
            .Select(AsSaved)
            .SingleOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<SavedPlaylist> AddAsync(
        string owner,
        string name,
        IReadOnlyList<string> songIds,
        CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var ownerId = await context.Accounts
            .Where(account => account.Username == owner)
            .Select(account => account.Id)
            .SingleOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
        var now = time.GetUtcNow();
        var playlist = new SavedPlaylist
        {
            Id = $"pl-{Guid.CreateVersion7():n}",
            Name = name,
            Owner = owner,
            SongIds = [.. songIds],
            Created = now,
            Changed = now,
        };

        // An owner gone by now keeps nothing, and the caller still gets the playlist it asked for.
        if (ownerId is not null)
        {
            context.Playlists.Add(new PlaylistRow
            {
                Id = playlist.Id,
                OwnerId = ownerId,
                Name = name,
                SongIds = [.. songIds],
                Created = now,
                Changed = now,
            });
            await AccountGone.IgnoreAsync(() => context.SaveChangesAsync(cancellationToken)).ConfigureAwait(false);
        }

        return playlist;
    }

    public async Task<SavedPlaylist?> ChangeAsync(
        string playlistId,
        Func<SavedPlaylist, Task<SavedPlaylist>> change,
        CancellationToken cancellationToken)
    {
        if (Nul.In(playlistId))
        {
            return null;
        }

        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        using var transaction = await context.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        // Whoever holds the row's lock changes the playlist; the others wait here, then read what it left.
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""SELECT 1 FROM listening.playlists WHERE "Id" = {playlistId} FOR UPDATE""",
            cancellationToken).ConfigureAwait(false);
        var current = await context.Playlists
            .Where(playlist => playlist.Id == playlistId)
            .Select(AsSaved)
            .SingleOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
        if (current is null)
        {
            return null;
        }

        var changed = await change(current).ConfigureAwait(false);
        var songIds = changed.SongIds.ToArray();
        var now = time.GetUtcNow();
        await context.Playlists
            .Where(row => row.Id == playlistId)
            .ExecuteUpdateAsync(
                row => row
                    .SetProperty(playlist => playlist.Name, changed.Name)
                    .SetProperty(playlist => playlist.Comment, changed.Comment)
                    .SetProperty(playlist => playlist.IsPublic, changed.IsPublic)
                    .SetProperty(playlist => playlist.SongIds, songIds)
                    .SetProperty(playlist => playlist.Changed, now),
                cancellationToken)
            .ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return changed with { Changed = now };
    }

    public async Task DeleteAsync(string playlistId, CancellationToken cancellationToken)
    {
        if (Nul.In(playlistId))
        {
            return;
        }

        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await context.Playlists
            .Where(playlist => playlist.Id == playlistId)
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);
    }
}
