using Fonoteca.Api.Endpoints;
using Fonoteca.Data;
using Fonoteca.Api.Library;
using Fonoteca.Domain.Abstractions;
using Fonoteca.Domain.Acquisition;

namespace Fonoteca.Api.Acquisition;

/// <summary>
/// The library half of a download: the provider's tracks are ready, and this
/// puts them where they belong (ADR 0023).
/// </summary>
/// <remarks>
/// Runs under <c>LibraryWorkGate</c>, from <see cref="DownloadWorker"/>, one
/// album at a time. What it does with the files depends on whether the provider
/// <i>describes albums</i>: one that does (Qobuz) has its download filed in the
/// catalogue as the shop described it and its tags written, as ADR 0011
/// records; one that does not (a video, a torrent of unknown contents) lands
/// its files under <c>Artist/Album</c> and has a scan find them, so the passes
/// decide what they are. Nothing here ever believes a provider about an album
/// it cannot describe.
/// </remarks>
public sealed class AlbumImport(
    AlbumFetch fetch,
    AlbumReplacementService replacements,
    Acquiring acquiring,
    LibraryScanService scans)
{
    /// <returns>What was fetched and filed, and whether a scan ran so the passes may follow.</returns>
    public async Task<(AlbumUpgrade Result, bool Scanned)> RunAsync(
        DownloadJob job,
        DownloadProviderClient provider,
        CancellationToken cancellationToken)
    {
        var downloadId = job.ProviderDownloadId!;

        var album = await provider.GetAlbumAsync(job.AlbumId, cancellationToken).ConfigureAwait(false)
            ?? throw new ProviderRejectedException(provider.Name, $"{provider.Name} has no album {job.AlbumId}.");

        var status = await provider.StatusAsync(downloadId, cancellationToken).ConfigureAwait(false)
            ?? throw new ProviderRejectedException(provider.Name, $"{provider.Name} no longer has this download.");

        if (job.Kind == DownloadJobKind.Track)
        {
            // Neither filed nor tagged: the track lands under the name a
            // whole-album download would give it, so downloading the album
            // afterwards finds it and files the lot.
            var track = await fetch
                .FetchAsync(provider, downloadId, status, album, replacing: false, job.TrackId, cancellationToken)
                .ConfigureAwait(false);

            return (new AlbumUpgrade(track, null, null), false);
        }

        var describes = (await provider.InfoAsync(cancellationToken).ConfigureAwait(false)).DescribesAlbums;

        return job.HeldFolder is null
            ? await LandAsync(job, provider, downloadId, status, album, describes, cancellationToken).ConfigureAwait(false)
            : await ReplaceAsync(job, provider, downloadId, status, album, describes, cancellationToken).ConfigureAwait(false);
    }

    private async Task<(AlbumUpgrade, bool)> LandAsync(
        DownloadJob job,
        DownloadProviderClient provider,
        string downloadId,
        Download.Contract.DownloadStatusBody status,
        OfferedAlbum album,
        bool describes,
        CancellationToken cancellationToken)
    {
        var download = await fetch
            .FetchAsync(provider, downloadId, status, album, replacing: false, onlyTrackId: null, cancellationToken)
            .ConfigureAwait(false);

        var filing = describes
            ? await acquiring
                .FileAsync(album, download, job.ActorId, download.Folder, moved: false, replacedKnown: false, cancellationToken)
                .ConfigureAwait(false)
            : null;

        return (new AlbumUpgrade(download, null, filing), !describes && await ScanAsync(download, cancellationToken).ConfigureAwait(false));
    }

    private async Task<(AlbumUpgrade, bool)> ReplaceAsync(
        DownloadJob job,
        DownloadProviderClient provider,
        string downloadId,
        Download.Contract.DownloadStatusBody status,
        OfferedAlbum album,
        bool describes,
        CancellationToken cancellationToken)
    {
        AlbumDownload fetched;

        try
        {
            fetched = await fetch
                .FetchAsync(provider, downloadId, status, album, replacing: true, onlyTrackId: null, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception cause) when (cause is not OperationCanceledException)
        {
            // Hidden, so nothing else would ever clear it. A failed track is
            // an answer rather than an exception, and is kept to resume — and
            // so is a fetch stopped by the host shutting down.
            fetch.Discard(album);
            throw;
        }

        // Asked before the old rows go with the old files.
        var known = await acquiring.Filing.KnownToMusicBrainzAsync(job.HeldFolder!, cancellationToken).ConfigureAwait(false);

        var replacement = await replacements
            .ReplaceAsync(job.HeldFolder!, job.HeldFiles, fetched, cancellationToken)
            .ConfigureAwait(false);

        var replaced = replacement.ArchivedTo is not null;

        // Filed only where the download took the old album's place.
        var filing = replaced && describes
            ? await acquiring
                .FileAsync(album, fetched, job.ActorId, replacement.DownloadedTo, moved: true, replacedKnown: known, cancellationToken)
                .ConfigureAwait(false)
            : null;

        // A playlist naming the old rip's file follows it to the new one of
        // the same name, where the format alone changed: the owner's choice.
        if (replaced)
        {
            await acquiring.Playlists
                .FollowFormatsAsync(filing?.Folder ?? replacement.DownloadedTo, CancellationToken.None)
                .ConfigureAwait(false);
        }

        var scanned = replaced && !describes && await ScanAsync(fetched, cancellationToken).ConfigureAwait(false);

        return (new AlbumUpgrade(fetched, replacement, filing), scanned);
    }

    private async Task<bool> ScanAsync(AlbumDownload download, CancellationToken cancellationToken) =>
        download.Downloaded > 0
        && (await scans.ScanAsync(cancellationToken).ConfigureAwait(false)).Status == LibraryScanStatus.Completed;
}
