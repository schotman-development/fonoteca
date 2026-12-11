using System.Globalization;
using Fonoteca.Kernel.Events;
using Fonoteca.Library.Index;
using Microsoft.EntityFrameworkCore;

namespace Fonoteca.Library.Writing;

/// <summary>
/// Says in the event log what the journal has just recorded. An undoable change offers its journal
/// entry's id as the follow-up, and the event is about the album the changed folder or songs belong to,
/// so that album's page can list its own.
/// </summary>
internal sealed class JournalAnnouncer(IDbContextFactory<LibraryDbContext> database, IEventLog log)
{
    public const string Source = "Library";

    public async Task AnnounceAsync(JournalRow entry, long entryId, CancellationToken cancellationToken)
    {
        var albumId = await FindAlbumIdAsync(entry, cancellationToken).ConfigureAwait(false);
        EventScope? scope = albumId is not null ? new(EventScopeKind.Album, albumId)
            : entry.FolderId is not null ? new(EventScopeKind.Folder, entry.FolderId)
            : null;
        await log.AppendAsync(
            new NewEvent(
                Source,
                entry.Sentence,
                new Dictionary<string, long> { ["files"] = entry.SongIds.Length },
                entry.IsDryRun ? null : new FollowUp(FollowUpKind.Undo, [entryId.ToString(CultureInfo.InvariantCulture)]),
                scope),
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The album the entry's folder holds, else the one its songs are on; null where the index has neither.</summary>
    public async Task<string?> FindAlbumIdAsync(JournalRow entry, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var folderId = entry.FolderId;
        var byFolder = folderId is null
            ? null
            : await context.Albums.AsNoTracking().Where(album => album.FolderId == folderId)
                .Select(album => album.Id).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        if (byFolder is not null)
        {
            return byFolder;
        }

        var songIds = entry.SongIds;
        return await context.Songs.AsNoTracking().Where(song => songIds.Contains(song.SongId))
            .Select(song => song.AlbumId).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
    }
}
