using System.Text.Json;
using Fonoteca.Acquisition.Storage;
using Fonoteca.Acquisition.Upgrade;
using Fonoteca.Kernel.Facts;
using Fonoteca.Sdk.Audio;
using Fonoteca.Sdk.Downloads;

namespace Fonoteca.Acquisition.Download;

internal sealed class Downloads(
    Providers providers,
    DownloadStore store,
    DownloadWake wake,
    Inbox inbox,
    AcquisitionOptions options,
    IHeldQuality heldQuality,
    ISystemFacts systemFacts,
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

    public Task<StartResult> StartAsync(string providerId, string albumId, IReadOnlyList<string>? trackIds, CancellationToken cancellationToken) =>
        StartAsync(providerId, albumId, trackIds, replacesAlbumId: null, cancellationToken);

    public Task<StartResult> StartReplacementAsync(string providerId, string albumId, string replacesAlbumId, CancellationToken cancellationToken) =>
        StartAsync(providerId, albumId, null, replacesAlbumId, cancellationToken);

    private async Task<StartResult> StartAsync(
        string providerId,
        string albumId,
        IReadOnlyList<string>? trackIds,
        string? replacesAlbumId,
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

        ReplacedAlbum? replaces = null;
        if (replacesAlbumId is not null)
        {
            var refused = await CheckReplacementAsync(album, replacesAlbumId, cancellationToken).ConfigureAwait(false);
            if (refused.Outcome is not null)
            {
                return new StartResult(refused.Outcome.Value);
            }

            replaces = refused.Replaces;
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
            CoverUrl = album.CoverUrl,
            Format = AudioFormatText.Of(album.Quality),
            Year = YearOf(album.ReleaseDate),
            BytesTotal = SizeEstimate.Of(album, wanted),
            ReplacesJson = replaces?.ToJson(),
            State = DownloadState.Queued,
            Created = now,
            Updated = now,
        };
        if (!await store.TryAddAsync(row, cancellationToken).ConfigureAwait(false))
        {
            var active = await store.FindActiveAsync(providerId, album.Id, cancellationToken).ConfigureAwait(false);
            return new StartResult(StartOutcome.AlreadyActive, active is null ? null : await ToJobAsync(active, cancellationToken).ConfigureAwait(false));
        }

        wake.Signal();
        return new StartResult(StartOutcome.Started, row.ToJob(now));
    }

    public async Task<IReadOnlyList<DownloadJob>> GetAllAsync(CancellationToken cancellationToken) =>
        await ToJobsAsync(await store.ListAsync(cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);

    public async Task<DownloadJob?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        await store.FindAsync(id, cancellationToken).ConfigureAwait(false) is { } row
            ? await ToJobAsync(row, cancellationToken).ConfigureAwait(false)
            : null;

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

    public Task<bool> PauseAsync(Guid id, CancellationToken cancellationToken) => store.PauseAsync(id, cancellationToken);

    public Task<bool> ResumeAsync(Guid id, CancellationToken cancellationToken) => Resumed(store.ResumeAsync(id, cancellationToken));

    public Task<int> PauseAllAsync(CancellationToken cancellationToken) => store.PauseAllAsync(cancellationToken);

    public async Task<int> ResumeAllAsync(CancellationToken cancellationToken)
    {
        var resumed = await store.ResumeAllAsync(cancellationToken).ConfigureAwait(false);
        if (resumed > 0)
        {
            wake.Signal();
        }

        return resumed;
    }

    public async Task<RetryOutcome> RetryAsync(Guid id, CancellationToken cancellationToken)
    {
        var outcome = await store.RetryAsync(id, cancellationToken).ConfigureAwait(false);
        if (outcome == RetryOutcome.Done)
        {
            wake.Signal();
        }

        return outcome;
    }

    private async Task<bool> Resumed(Task<bool> resuming)
    {
        var resumed = await resuming.ConfigureAwait(false);
        if (resumed)
        {
            wake.Signal();
        }

        return resumed;
    }

    /// <summary>What a replacement needs before anything is fetched: writes allowed, a place for the old files, the same album, a better one.</summary>
    private async Task<(StartOutcome? Outcome, ReplacedAlbum? Replaces)> CheckReplacementAsync(
        OfferedAlbum album,
        string replacesAlbumId,
        CancellationToken cancellationToken)
    {
        if (!(await systemFacts.GetAsync(cancellationToken).ConfigureAwait(false)).FileWritesAllowed || string.IsNullOrWhiteSpace(options.ReplacedPath))
        {
            return (StartOutcome.ReplacementNotAllowed, null);
        }

        if (await heldQuality.FindAsync([replacesAlbumId], cancellationToken).ConfigureAwait(false) is not [{ } held, ..])
        {
            return (StartOutcome.NoSuchHeldAlbum, null);
        }

        if (!UpgradeRule.IsSameAlbum(held.Artist, held.Title, album.Artist, album.Title))
        {
            return (StartOutcome.NotTheSameAlbum, null);
        }

        if (!UpgradeRule.IsUpgrade(held, album.Quality, album.TrackCount))
        {
            return (StartOutcome.NotAnUpgrade, null);
        }

        var songs = await heldQuality.GetSongsAsync(replacesAlbumId, cancellationToken).ConfigureAwait(false);
        return ReplacedAlbum.From(held, songs) is { } replaces ? (null, replaces) : (StartOutcome.NoSuchHeldAlbum, null);
    }

    private async Task<IReadOnlyList<DownloadJob>> ToJobsAsync(IReadOnlyList<DownloadRow> rows, CancellationToken cancellationToken)
    {
        var jobs = new List<DownloadJob>(rows.Count);
        foreach (var row in rows)
        {
            jobs.Add(await ToJobAsync(row, cancellationToken).ConfigureAwait(false));
        }

        return jobs;
    }

    /// <summary>
    /// The job, with the library's album for what it filed where a scan has made one by now: it is
    /// asked for when the list is read, and kept once found.
    /// </summary>
    private async Task<DownloadJob> ToJobAsync(DownloadRow row, CancellationToken cancellationToken)
    {
        if (row is { State: DownloadState.Done, FiledAlbumId: null, FiledTo: { } folder, FiledRootId: { } rootId }
            && await heldQuality.FindAlbumIdInFolderAsync(rootId, folder.Replace('\\', '/'), cancellationToken).ConfigureAwait(false) is { } albumId)
        {
            row.FiledAlbumId = albumId;
            await store.SetFiledAlbumAsync(row.Id, albumId, cancellationToken).ConfigureAwait(false);
        }

        return row.ToJob(time.GetUtcNow());
    }

    /// <summary>A date as a provider writes it, "1969" or "1969-09-26": its year.</summary>
    private static int? YearOf(string? date) =>
        date is { Length: >= 4 } && int.TryParse(date.AsSpan(0, 4), out var year) ? year : null;
}
