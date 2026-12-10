using System.Text.Json;
using Fonoteca.Acquisition.Storage;
using Fonoteca.Sdk.Downloads;

namespace Fonoteca.Acquisition.Download;

internal sealed class Downloads(
    Providers providers,
    DownloadStore store,
    DownloadWake wake,
    Inbox inbox,
    TimeProvider time) : IDownloads
{
    private const int SearchResults = 25;

    public async Task<IReadOnlyList<ProviderInfo>> GetProvidersAsync(CancellationToken cancellationToken)
    {
        var infos = new List<ProviderInfo>();
        foreach (var id in providers.Ids)
        {
            try
            {
                infos.Add(await providers.Find(id)!.GetInfoAsync(cancellationToken).ConfigureAwait(false) with { Id = id });
            }
            catch (ProviderException unavailable)
            {
                infos.Add(new ProviderInfo(id, id, "", false, Configured: true, CanDownload: false, unavailable.Message));
            }
        }

        infos.AddRange(providers.Refused.Select(refused => new ProviderInfo(refused.Key, refused.Key, "", false, Configured: false, CanDownload: false, refused.Value)));
        return infos;
    }

    public async Task<IReadOnlyList<OfferedAlbumSummary>?> SearchAsync(string providerId, string query, CancellationToken cancellationToken) =>
        providers.Find(providerId) is { } provider
            ? await provider.SearchAsync(query, SearchResults, cancellationToken).ConfigureAwait(false)
            : null;

    public async Task<OfferedAlbum?> FindAlbumAsync(string providerId, string albumId, CancellationToken cancellationToken) =>
        providers.Find(providerId) is { } provider && ProviderIds.IsValid(albumId)
            ? await provider.FindAlbumAsync(albumId, cancellationToken).ConfigureAwait(false)
            : null;

    public async Task<StartResult> StartAsync(
        string providerId,
        string albumId,
        IReadOnlyList<string>? trackIds,
        CancellationToken cancellationToken)
    {
        if (providers.Find(providerId) is not { } provider)
        {
            return new StartResult(StartOutcome.NoSuchProvider);
        }

        if (!ProviderIds.IsValid(albumId) || trackIds?.Any(id => !ProviderIds.IsValid(id)) == true)
        {
            return new StartResult(StartOutcome.BadId);
        }

        var info = await provider.GetInfoAsync(cancellationToken).ConfigureAwait(false);
        if (!info.CanDownload)
        {
            return new StartResult(StartOutcome.CannotDownload, Problem: info.Problem);
        }

        if (await provider.FindAlbumAsync(albumId, cancellationToken).ConfigureAwait(false) is not { } album)
        {
            return new StartResult(StartOutcome.NoSuchAlbum);
        }

        var wanted = trackIds?.Distinct().ToArray();
        if (wanted is not null && (wanted.Length == 0 || wanted.Any(id => !album.Tracks.Any(track => track.Id == id && track.Available))))
        {
            return new StartResult(StartOutcome.NoSuchTrack);
        }

        var now = time.GetUtcNow();
        var row = new DownloadRow
        {
            Id = Guid.CreateVersion7(),
            ProviderId = providerId,
            AlbumId = album.Id,
            Artist = ProviderText.Clean(album.Artist ?? (album.Artists.Count > 0 ? album.Artists[0] : null) ?? ""),
            Title = ProviderText.Clean(album.Title),
            AlbumJson = JsonSerializer.Serialize(album, ProviderJson.Options),
            TrackIds = wanted,
            State = DownloadState.Queued,
            Created = now,
            Updated = now,
        };
        if (!await store.TryAddAsync(row, cancellationToken).ConfigureAwait(false))
        {
            var active = await store.FindActiveAsync(providerId, album.Id, cancellationToken).ConfigureAwait(false);
            return new StartResult(StartOutcome.AlreadyActive, active?.ToJob());
        }

        wake.Signal();
        return new StartResult(StartOutcome.Started, row.ToJob());
    }

    public async Task<IReadOnlyList<DownloadJob>> GetAllAsync(CancellationToken cancellationToken) =>
        (await store.ListAsync(cancellationToken).ConfigureAwait(false)).Select(row => row.ToJob()).ToList();

    public async Task<DownloadJob?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        (await store.FindAsync(id, cancellationToken).ConfigureAwait(false))?.ToJob();

    public async Task<AnswerOutcome> AnswerAsync(Guid id, bool fileAnyway, CancellationToken cancellationToken)
    {
        if (await store.FindAsync(id, cancellationToken).ConfigureAwait(false) is not { } row)
        {
            return AnswerOutcome.NoSuchDownload;
        }

        var changed = fileAnyway
            ? await store.MoveAsync(id, DownloadState.AwaitingAnswer, DownloadState.Filing, null, cancellationToken).ConfigureAwait(false)
            : await store.MoveAsync(id, DownloadState.AwaitingAnswer, DownloadState.Cancelled, "Not filed: the library holds it", cancellationToken).ConfigureAwait(false);
        if (!changed)
        {
            return AnswerOutcome.NotAsking;
        }

        if (fileAnyway)
        {
            wake.Signal();
        }
        else
        {
            await Abandon.OfAsync(row, providers, inbox, store, cancellationToken).ConfigureAwait(false);
        }

        return AnswerOutcome.Done;
    }

    public async Task<bool> CancelAsync(Guid id, CancellationToken cancellationToken)
    {
        if (await store.FindAsync(id, cancellationToken).ConfigureAwait(false) is not { State: not (DownloadState.Filing or DownloadState.Done or DownloadState.Failed or DownloadState.Cancelled) } row)
        {
            return false;
        }

        if (!await store.MoveAsync(id, row.State, DownloadState.Cancelled, "Cancelled", cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        // The worker clears up what it was in the middle of; a download nobody works on is cleared here.
        if (row.State != DownloadState.Fetching)
        {
            await Abandon.OfAsync(row, providers, inbox, store, cancellationToken).ConfigureAwait(false);
        }

        return true;
    }
}
