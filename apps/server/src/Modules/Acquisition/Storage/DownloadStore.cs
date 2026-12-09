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
        [DownloadState.Queued, DownloadState.Fetching, DownloadState.AwaitingAnswer, DownloadState.Filing];

    private static readonly DownloadState[] Ended = [DownloadState.Done, DownloadState.Failed, DownloadState.Cancelled];

    /// <summary>The state the one-album-at-a-time index covers, written out for the migration.</summary>
    public const string ActiveFilter = "\"State\" IN ('Queued', 'Fetching', 'AwaitingAnswer', 'Filing')";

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

    public Task<bool> SetFiledToAsync(Guid id, string folder, CancellationToken cancellationToken) =>
        ChangedAsync(
            id,
            row => row.State == DownloadState.Filing,
            changes => changes.SetProperty(row => row.FiledTo, folder),
            cancellationToken);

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

    private async Task<bool> ChangedAsync(
        Guid id,
        System.Linq.Expressions.Expression<Func<DownloadRow, bool>> expected,
        Action<UpdateSettersBuilder<DownloadRow>> changes,
        CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var now = time.GetUtcNow();
        var rows = await context.Downloads
            .Where(row => row.Id == id)
            .Where(expected)
            .ExecuteUpdateAsync(
                setters =>
                {
                    changes(setters);
                    setters.SetProperty(row => row.Updated, now);
                },
                cancellationToken)
            .ConfigureAwait(false);
        return rows == 1;
    }
}
