using Fonoteca.Library.Index;
using Microsoft.EntityFrameworkCore;

namespace Fonoteca.Library.Browsing;

internal sealed class LibraryFolders(LibraryOptions options, IDbContextFactory<LibraryDbContext> database)
    : ILibraryFolders
{
    public Task<IReadOnlyList<MusicRoot>> GetRootsAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<MusicRoot>>(
            options.Roots.Select(root => new MusicRoot(root.Id, root.Name)).ToList());

    public async Task<DateTimeOffset> GetLastChangedAsync(CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var state = await context.State.AsNoTracking().SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        return state?.LastChanged ?? DateTimeOffset.UnixEpoch;
    }

    public async Task<FolderContents> GetRootContentsAsync(MusicScope scope, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        return await ReadContentsAsync(context, null, scope, cancellationToken).ConfigureAwait(false);
    }

    public async Task<FolderListing?> FindFolderAsync(
        string folderId,
        MusicScope scope,
        CancellationToken cancellationToken)
    {
        folderId = Text.Askable(folderId);
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var folder = await context.Folders.Within(scope)
            .AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == folderId, cancellationToken)
            .ConfigureAwait(false);
        return folder is null
            ? null
            : new FolderListing(
                folder.ToFolder(),
                await ReadContentsAsync(context, folderId, scope, cancellationToken).ConfigureAwait(false));
    }

    /// <summary>What lies in a folder, or in the roots themselves for no folder.</summary>
    private static async Task<FolderContents> ReadContentsAsync(
        LibraryDbContext context,
        string? folderId,
        MusicScope scope,
        CancellationToken cancellationToken)
    {
        var folders = await context.Folders.Within(scope)
            .AsNoTracking()
            .Where(folder => folder.ParentId == folderId)
            .OrderBy(folder => folder.SortKey)
            .ThenBy(folder => folder.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var songs = await context.Songs.Within(scope)
            .AsNoTracking()
            .Where(song => song.FolderId == folderId)
            .OrderBy(song => song.Disc)
            .ThenBy(song => song.Track)
            .ThenBy(song => song.Path)
            .Select(song => song.Song)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return new FolderContents(
            folders.Select(folder => folder.ToFolder()).ToList(),
            songs.DistinctBy(song => song.Id).ToList());
    }
}
