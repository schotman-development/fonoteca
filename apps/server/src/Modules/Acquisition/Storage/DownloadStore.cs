using Fonoteca.Acquisition.Download;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query;
using Npgsql;

namespace Fonoteca.Acquisition.Storage;

/// <summary>
/// The list of downloads. Every change names the state it expects, so a person's cancelling and the
/// worker's next step cannot both win: the one that comes second changes nothing and is told so.
/// </summary>
internal sealed class DownloadStore(IDbContextFactory<AcquisitionDbContext> database, TimeProvider time)
{
    private const string UniqueViolation = "23505";

    private static readonly DownloadState[] Active =
        [DownloadState.Queued, DownloadState.Fetching, DownloadState.AwaitingAnswer, DownloadState.Filing, DownloadState.Paused];

    private static readonly DownloadState[] Ended = [DownloadState.Done, DownloadState.Failed, DownloadState.Cancelled];

    /// <summary>The state the one-album-at-a-time index covers, written out for the migration.</summary>
    public const string ActiveFilter = "\"State\" IN ('Queued', 'Fetching', 'AwaitingAnswer', 'Filing', 'Paused')";

    public async Task<IReadOnlyList<DownloadRow>> ListAsync(CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        return await context.Downloads.AsNoTracking().OrderByDescending(row => row.Created).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<DownloadRow?> FindAsync(Guid id, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        return await context.Downloads.AsNoTracking().FirstOrDefaultAsync(row => row.Id == id, cancellationToken).ConfigureAwait(false);
    }

    public async Task<DownloadRow?> FindActiveAsync(string providerId, string albumId, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        return await context.Downloads.AsNoTracking()
            .FirstOrDefaultAsync(row => row.ProviderId == providerId && row.AlbumId == albumId && Active.Contains(row.State), cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>The one waiting longest that has something left to do; a person's answer is waited for elsewhere.</summary>
    public async Task<DownloadRow?> NextAsync(CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        return await context.Downloads.AsNoTracking()
            .Where(row => row.State == DownloadState.Queued || row.State == DownloadState.Fetching || row.State == DownloadState.Filing)
            .OrderBy(row => row.Created)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>Adds the row, or returns false where an album of this provider is already being downloaded.</summary>
    public async Task<bool> TryAddAsync(DownloadRow row, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        context.Downloads.Add(row);
        try
        {
            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (DbUpdateException failed) when (failed.InnerException is PostgresException { SqlState: UniqueViolation })
        {
            return false;
        }
    }

    public Task<bool> MoveAsync(Guid id, DownloadState from, DownloadState to, string? message, CancellationToken cancellationToken) =>
        ChangedAsync(
            id,
            row => row.State == from,
            changes => changes.SetProperty(row => row.State, to).SetProperty(row => row.Message, row => message ?? row.Message),
            cancellationToken);

    public Task<bool> EndAsync(Guid id, DownloadState to, string? message, CancellationToken cancellationToken) =>
        ChangedAsync(
            id,
            row => Active.Contains(row.State),
            changes => changes.SetProperty(row => row.State, to).SetProperty(row => row.Message, message),
            cancellationToken);

    public Task<bool> SetProgressAsync(Guid id, double progress, string? message, CancellationToken cancellationToken) =>
        ChangedAsync(
            id,
            row => row.State == DownloadState.Fetching,
            changes => changes.SetProperty(row => row.Progress, progress).SetProperty(row => row.Message, message),
            cancellationToken);

    public Task<bool> SetProviderDownloadIdAsync(Guid id, string providerDownloadId, CancellationToken cancellationToken) =>
        ChangedAsync(
            id,
            row => row.State == DownloadState.Fetching,
            changes => changes.SetProperty(row => row.ProviderDownloadId, providerDownloadId),
            cancellationToken);

    public Task<bool> HoldAsync(Guid id, string[] held, CancellationToken cancellationToken) =>
        ChangedAsync(
            id,
            row => row.State == DownloadState.Fetching,
            changes => changes.SetProperty(row => row.State, DownloadState.AwaitingAnswer).SetProperty(row => row.Held, held),
            cancellationToken);

    public Task<bool> SetFiledToAsync(Guid id, string folder, int rootId, CancellationToken cancellationToken) =>
        ChangedAsync(
            id,
            row => row.State == DownloadState.Filing,
            changes => changes.SetProperty(row => row.FiledTo, folder).SetProperty(row => row.FiledRootId, rootId),
            cancellationToken);

    public Task<bool> SetFiledAlbumAsync(Guid id, string albumId, CancellationToken cancellationToken) =>
        ChangedAsync(id, row => row.FiledAlbumId == null, changes => changes.SetProperty(row => row.FiledAlbumId, albumId), cancellationToken);

    /// <summary>Notes where this run of fetching began; <paramref name="bytesTotal"/> is exact where the provider announced every size.</summary>
    public Task<bool> BeginFetchAsync(Guid id, DateTimeOffset at, long bytesBase, long? bytesTotal, CancellationToken cancellationToken) =>
        ChangedAsync(
            id,
            row => row.State == DownloadState.Fetching,
            changes => changes
                .SetProperty(row => row.FetchStarted, at)
                .SetProperty(row => row.BytesBase, bytesBase)
                .SetProperty(row => row.BytesDone, bytesBase)
                .SetProperty(row => row.BytesTotal, row => bytesTotal ?? row.BytesTotal)
                .SetProperty(row => row.BytesTotalExact, bytesTotal != null),
            cancellationToken);

    public Task<bool> SetBytesDoneAsync(Guid id, long bytesDone, CancellationToken cancellationToken) =>
        ChangedAsync(id, row => row.State == DownloadState.Fetching, changes => changes.SetProperty(row => row.BytesDone, bytesDone), cancellationToken);

    /// <summary>False where it was neither queued nor being fetched.</summary>
    public Task<bool> PauseAsync(Guid id, CancellationToken cancellationToken) =>
        ChangedAsync(
            id,
            row => row.State == DownloadState.Queued || row.State == DownloadState.Fetching,
            changes => changes.SetProperty(row => row.State, DownloadState.Paused),
            cancellationToken);

    public Task<bool> ResumeAsync(Guid id, CancellationToken cancellationToken) =>
        ChangedAsync(
            id,
            row => row.State == DownloadState.Paused,
            changes => changes.SetProperty(row => row.State, DownloadState.Queued),
            cancellationToken);

    /// <summary>How many were paused.</summary>
    public Task<int> PauseAllAsync(CancellationToken cancellationToken) =>
        UpdatedAsync(
            null,
            row => row.State == DownloadState.Queued || row.State == DownloadState.Fetching,
            changes => changes.SetProperty(row => row.State, DownloadState.Paused),
            cancellationToken);

    /// <summary>How many were resumed.</summary>
    public Task<int> ResumeAllAsync(CancellationToken cancellationToken) =>
        UpdatedAsync(
            null,
            row => row.State == DownloadState.Paused,
            changes => changes.SetProperty(row => row.State, DownloadState.Queued),
            cancellationToken);

    /// <summary>
    /// Starts a failed download again with the tracks it was asked for. A failure while filing goes back
    /// to filing, since its files are in the inbox and the library; any other starts over at the provider.
    /// </summary>
    public async Task<RetryOutcome> RetryAsync(Guid id, CancellationToken cancellationToken)
    {
        if (await FindAsync(id, cancellationToken).ConfigureAwait(false) is not { } row)
        {
            return RetryOutcome.NoSuchDownload;
        }

        var filing = row.FiledTo is not null;
        try
        {
            var changed = await UpdatedAsync(
                id,
                failed => failed.State == DownloadState.Failed,
                changes => changes
                    .SetProperty(failed => failed.State, filing ? DownloadState.Filing : DownloadState.Queued)
                    .SetProperty(failed => failed.Message, (string?)null)
                    .SetProperty(failed => failed.Progress, 0d)
                    .SetProperty(failed => failed.BytesDone, 0L)
                    .SetProperty(failed => failed.BytesBase, 0L)
                    .SetProperty(failed => failed.FetchStarted, (DateTimeOffset?)null)
                    .SetProperty(failed => failed.ProviderDownloadId, failed => filing ? failed.ProviderDownloadId : null),
                cancellationToken).ConfigureAwait(false);
            return changed == 1 ? RetryOutcome.Done : RetryOutcome.NotFailed;
        }
        catch (Exception failed) when (IsUniqueViolation(failed))
        {
            return RetryOutcome.AlreadyActive;
        }
    }

    public Task<bool> NoteAsync(Guid id, string message, CancellationToken cancellationToken) =>
        ChangedAsync(id, row => true, changes => changes.SetProperty(row => row.Message, message), cancellationToken);

    /// <summary>Forgets what ended before <paramref name="before"/>.</summary>
    public async Task PruneAsync(DateTimeOffset before, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await context.Downloads
            .Where(row => Ended.Contains(row.State) && row.Updated < before)
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    private static bool IsUniqueViolation(Exception failed) =>
        failed is PostgresException { SqlState: UniqueViolation } or DbUpdateException { InnerException: PostgresException { SqlState: UniqueViolation } };

    private async Task<bool> ChangedAsync(
        Guid id,
        System.Linq.Expressions.Expression<Func<DownloadRow, bool>> expected,
        Action<UpdateSettersBuilder<DownloadRow>> changes,
        CancellationToken cancellationToken) =>
        await UpdatedAsync(id, expected, changes, cancellationToken).ConfigureAwait(false) == 1;

    /// <summary>Changes the rows in the expected state, of one download or, where <paramref name="id"/> is null, of all.</summary>
    private async Task<int> UpdatedAsync(
        Guid? id,
        System.Linq.Expressions.Expression<Func<DownloadRow, bool>> expected,
        Action<UpdateSettersBuilder<DownloadRow>> changes,
        CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var now = time.GetUtcNow();
        return await context.Downloads
            .Where(row => id == null || row.Id == id)
            .Where(expected)
            .ExecuteUpdateAsync(
                setters =>
                {
                    changes(setters);
                    setters.SetProperty(row => row.Updated, now);
                },
                cancellationToken)
            .ConfigureAwait(false);
    }
}
