using System.Text.Json;
using Fonoteca.Acquisition.Storage;
using Fonoteca.Kernel.Events;
using Fonoteca.Kernel.Facts;
using Fonoteca.Sdk.Downloads;

namespace Fonoteca.Acquisition.Download;

/// <summary>
/// Takes a download from the provider into the inbox, checks it, and files it in a music root. One at
/// a time, since two runs writing one album's paths corrupt each other.
/// </summary>
internal sealed class DownloadRun(
    AcquisitionOptions options,
    Providers providers,
    DownloadStore store,
    DownloadWake wake,
    Inbox inbox,
    IMusicRoots roots,
    IHeldAlbums heldAlbums,
    IMusicFiled musicFiled,
    ISystemFacts systemFacts,
    IEventLog log,
    TimeProvider time) : IDownloadRun
{
    private const string PartSuffix = ".part";

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var target = TargetRoot();
        EnsureInboxIsOutside();
        while (true)
        {
            await store.PruneAsync(time.GetUtcNow() - options.KeepEndedFor, cancellationToken).ConfigureAwait(false);
            if (await store.NextAsync(cancellationToken).ConfigureAwait(false) is not { } row)
            {
                await wake.WaitAsync(cancellationToken).ConfigureAwait(false);
                continue;
            }

            await CarryOutAsync(row, target, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task CarryOutAsync(DownloadRow row, RootFolder target, CancellationToken cancellationToken)
    {
        try
        {
            if (row.State != DownloadState.Filing)
            {
                row = await FetchAsync(row, target, cancellationToken).ConfigureAwait(false) ?? row;
            }

            if (row.State == DownloadState.Filing)
            {
                await FileAsync(row, target, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (ProviderException refused)
        {
            await FailAsync(row, refused.Message, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception failed) when (failed is IOException or UnauthorizedAccessException)
        {
            await FailAsync(row, $"A file could not be written: {failed.Message}", cancellationToken).ConfigureAwait(false);
        }
        catch (Exception failed) when (failed is not OperationCanceledException)
        {
            // One download's trouble, whatever it is, must not take the host down with it: it is said on the download.
            await FailAsync(row, $"The download failed unexpectedly: {failed.GetType().Name}: {failed.Message}", cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Fetches and checks the download. Returns the row as it stands next: <see cref="DownloadState.Filing"/>
    /// to go on, <see cref="DownloadState.AwaitingAnswer"/> to wait for a person, null where it was cancelled.
    /// </summary>
    private async Task<DownloadRow?> FetchAsync(DownloadRow row, RootFolder target, CancellationToken cancellationToken)
    {
        if (row.State == DownloadState.Queued
            && !await store.MoveAsync(row.Id, DownloadState.Queued, DownloadState.Fetching, null, cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        var provider = providers.Find(row.ProviderId)
            ?? throw new ProviderException($"The provider '{row.ProviderId}' is no longer configured");
        var album = JsonSerializer.Deserialize<OfferedAlbum>(row.AlbumJson, ProviderJson.Options)!;
        var providerDownloadId = row.ProviderDownloadId;
        if (providerDownloadId is null)
        {
            providerDownloadId = await provider.StartAsync(album.Id, row.TrackIds, cancellationToken).ConfigureAwait(false);
            if (!ProviderIds.IsValid(providerDownloadId))
            {
                throw new ProviderException("The provider answered a download without a usable id");
            }

            if (!await store.SetProviderDownloadIdAsync(row.Id, providerDownloadId, cancellationToken).ConfigureAwait(false))
            {
                await StopAsync(row, cancellationToken).ConfigureAwait(false);
                return null;
            }
        }

        var prepared = await WaitUntilReadyAsync(row, provider, providerDownloadId, cancellationToken).ConfigureAwait(false);
        if (prepared is null || !await FetchTracksAsync(row, provider, providerDownloadId, album, prepared, cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        var held = await FindHeldAsync(row, album, target, cancellationToken).ConfigureAwait(false);
        if (held.Count == 0)
        {
            if (await store.MoveAsync(row.Id, DownloadState.Fetching, DownloadState.Filing, null, cancellationToken).ConfigureAwait(false))
            {
                return await store.FindAsync(row.Id, cancellationToken).ConfigureAwait(false);
            }
        }
        else if (await store.HoldAsync(row.Id, [.. held], cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        // Cancelled after the last track: nobody else is going to clear what it fetched.
        await StopAsync(row, cancellationToken).ConfigureAwait(false);
        return null;
    }

    /// <summary>Null where the download was cancelled or paused meanwhile.</summary>
    private async Task<PreparationStatus?> WaitUntilReadyAsync(
        DownloadRow row,
        IDownloadProvider provider,
        string providerDownloadId,
        CancellationToken cancellationToken)
    {
        var seen = (Progress: -1d, Message: (string?)null);
        var lastChange = time.GetUtcNow();
        while (await IsWantedAsync(row.Id, cancellationToken).ConfigureAwait(false))
        {
            var status = await provider.GetStatusAsync(providerDownloadId, cancellationToken).ConfigureAwait(false);
            var message = status.Message is null ? null : ProviderText.Clean(status.Message);
            switch (status.State)
            {
                case PreparationStates.Ready:
                    return status;
                case PreparationStates.Failed:
                    throw new ProviderException(message ?? "The provider failed the download");
                case PreparationStates.Preparing:
                    break;
                default:
                    throw new ProviderException("The provider reported a state that contract v1 does not have");
            }

            var progress = Math.Clamp(status.Progress, 0, 1);
            if ((progress, message) != seen)
            {
                seen = (progress, message);
                lastChange = time.GetUtcNow();
                await store.SetProgressAsync(row.Id, progress, message, cancellationToken).ConfigureAwait(false);
            }
            else if (time.GetUtcNow() - lastChange > options.PrepareTimeout)
            {
                throw new ProviderException($"The provider has not moved for {options.PrepareTimeout.TotalMinutes:0} minutes");
            }

            await Task.Delay(options.PollInterval, time, cancellationToken).ConfigureAwait(false);
        }

        await StopAsync(row, cancellationToken).ConfigureAwait(false);
        return null;
    }

    /// <summary>False where the download was cancelled or paused meanwhile.</summary>
    private async Task<bool> FetchTracksAsync(
        DownloadRow row,
        IDownloadProvider provider,
        string providerDownloadId,
        OfferedAlbum album,
        PreparationStatus prepared,
        CancellationToken cancellationToken)
    {
        var folder = Path.Combine(inbox.Of(row.Id), AlbumLayout.ArtistFolder(album), AlbumLayout.AlbumFolder(album));
        Directory.CreateDirectory(folder);
        var files = NameFiles(album, prepared);
        var sizes = prepared.Tracks.Where(track => track.State != PreparedTrackStates.Skipped).Select(track => track.SizeBytes).ToList();
        var already = files.Where(file => file.Name.Length > 0 && File.Exists(Path.Combine(folder, file.Name))).Sum(file => new FileInfo(Path.Combine(folder, file.Name)).Length);
        await store.BeginFetchAsync(row.Id, time.GetUtcNow(), already, sizes.All(size => size is not null) ? sizes.Sum(size => size!.Value) : null, cancellationToken).ConfigureAwait(false);
        var done = already;
        var skipped = 0;
        foreach (var (track, name) in files)
        {
            if (!await IsWantedAsync(row.Id, cancellationToken).ConfigureAwait(false))
            {
                await StopAsync(row, cancellationToken).ConfigureAwait(false);
                return false;
            }

            if (track.State == PreparedTrackStates.Skipped)
            {
                skipped++;
                continue;
            }

            var path = Path.Combine(folder, name);
            var fetched = File.Exists(path);
            if (!await FetchTrackAsync(provider, providerDownloadId, track, path, cancellationToken).ConfigureAwait(false))
            {
                skipped++;
            }
            else if (!fetched)
            {
                done += new FileInfo(path).Length;
                await store.SetBytesDoneAsync(row.Id, done, cancellationToken).ConfigureAwait(false);
            }
        }

        if (files.Count == skipped)
        {
            throw new ProviderException("Nothing was on offer: the provider skipped every track");
        }

        if (skipped > 0)
        {
            await store.NoteAsync(row.Id, $"{skipped} of {files.Count} tracks were not on offer", cancellationToken).ConfigureAwait(false);
        }

        return true;
    }

    /// <summary>False where the provider does not offer the track after all.</summary>
    private static async Task<bool> FetchTrackAsync(
        IDownloadProvider provider,
        string providerDownloadId,
        PreparedTrack track,
        string path,
        CancellationToken cancellationToken)
    {
        if (File.Exists(path))
        {
            return true;
        }

        var part = path + PartSuffix;
        File.Delete(part);
        try
        {
            var length = await provider.FetchTrackAsync(providerDownloadId, track.Id, part, cancellationToken).ConfigureAwait(false);
            if (track.SizeBytes is { } announced && announced != length)
            {
                throw new ProviderException($"The provider announced {announced} bytes of a track and sent {length}");
            }
        }
        catch (ProviderException notOffered) when (notOffered.Failure == ProviderFailure.NotFound)
        {
            return false;
        }

        File.Move(part, path);
        return true;
    }

    /// <summary>Each track the provider has ready or skipped, with the file name it will have.</summary>
    private static List<(PreparedTrack Track, string Name)> NameFiles(OfferedAlbum album, PreparationStatus prepared)
    {
        var named = new List<(PreparedTrack, string)>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var track in prepared.Tracks)
        {
            if (track.State is not (PreparedTrackStates.Ready or PreparedTrackStates.Skipped))
            {
                throw new ProviderException($"The provider could not prepare a track: {ProviderText.Clean(track.Reason ?? "no reason given")}");
            }

            if (!ProviderIds.IsValid(track.Id))
            {
                throw new ProviderException("The provider prepared a track with an id that is not usable");
            }

            var offered = album.Tracks.FirstOrDefault(candidate => candidate.Id == track.Id)
                ?? throw new ProviderException("The provider prepared a track that is not on the album");
            var extension = AlbumLayout.AudioExtension(track.Extension);
            if (track.State == PreparedTrackStates.Skipped)
            {
                named.Add((track, ""));
                continue;
            }

            if (extension is null)
            {
                throw new ProviderException($"The provider sent a file type that is not audio: {ProviderText.Clean(track.Extension ?? "none")}");
            }

            var name = AlbumLayout.TrackFile(offered, album.DiscCount, extension);
            if (!names.Add(name))
            {
                throw new ProviderException($"Two tracks would be filed as '{name}'");
            }

            named.Add((track, name));
        }

        return named;
    }

    private async Task<IReadOnlyList<string>> FindHeldAsync(
        DownloadRow row,
        OfferedAlbum album,
        RootFolder target,
        CancellationToken cancellationToken)
    {
        var held = new List<string>();
        if (row.ReplacesJson is not null)
        {
            // The held album is what this download replaces: nobody is asked.
            return held;
        }

        if (Directory.Exists(Path.Combine(target.Path, AlbumLayout.ArtistFolder(album), AlbumLayout.AlbumFolder(album))))
        {
            held.Add($"The folder {AlbumLayout.ArtistFolder(album)}/{AlbumLayout.AlbumFolder(album)} exists");
        }

        held.AddRange(await heldAlbums.FindAsync(row.Artist, row.Title, cancellationToken).ConfigureAwait(false));
        return held;
    }

    private async Task FileAsync(DownloadRow row, RootFolder target, CancellationToken cancellationToken)
    {
        var album = JsonSerializer.Deserialize<OfferedAlbum>(row.AlbumJson, ProviderJson.Options)!;
        var artistFolder = AlbumLayout.ArtistFolder(album);
        var from = Path.Combine(inbox.Of(row.Id), artistFolder, AlbumLayout.AlbumFolder(album));
        var replaced = ReplacedAlbum.Of(row);
        var root = replaced is null ? target : roots.Roots.FirstOrDefault(candidate => candidate.Id == replaced.RootId)
            ?? throw new InvalidOperationException($"The music root {replaced.RootId} of the album being replaced is no longer configured.");
        var filedTo = row.FiledTo ?? (replaced?.Folder.Replace('/', Path.DirectorySeparatorChar) ?? FreeFolder(target, artistFolder, AlbumLayout.AlbumFolder(album)));
        if (row.FiledTo is null
            && !await store.SetFiledToAsync(row.Id, filedTo, root.Id, cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        if (replaced is not null)
        {
            if (!(await systemFacts.GetAsync(cancellationToken).ConfigureAwait(false)).FileWritesAllowed)
            {
                throw new IOException("File writes were switched off before the old files could be archived");
            }

            Replacement.ArchiveOnce(replaced, roots.Roots, Path.Combine(options.ReplacedPath, row.Id.ToString("N")));
        }

        var to = Path.Combine(root.Path, filedTo);
        Directory.CreateDirectory(to);

        // A restart after the last move has nothing left in the inbox: the album is filed already.
        var left = Directory.Exists(from) ? Directory.EnumerateFiles(from) : [];
        foreach (var file in left.Where(file => !file.EndsWith(PartSuffix, StringComparison.Ordinal)))
        {
            // The folder is one nothing else was in, so a file there is this download's own, half moved.
            var landing = Path.Combine(to, Path.GetFileName(file));
            File.Move(file, landing + PartSuffix, overwrite: true);
            File.Move(landing + PartSuffix, landing, overwrite: true);
        }

        var note = await ForgetAtProviderAsync(row, cancellationToken).ConfigureAwait(false);
        inbox.Remove(row.Id);
        await store.EndAsync(row.Id, DownloadState.Done, note ?? row.Message, cancellationToken).ConfigureAwait(false);
        await TellAsync($"Downloaded {row.Title} by {row.Artist}", row, cancellationToken).ConfigureAwait(false);
        await musicFiled.FiledAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// The album's folder, or where that is taken the first <c>Album (2)</c>, <c>(3)</c> that is free:
    /// a copy is never put over anything.
    /// </summary>
    private static string FreeFolder(RootFolder target, string artistFolder, string albumFolder)
    {
        var folder = Path.Combine(artistFolder, albumFolder);
        for (var copy = 2; Directory.Exists(Path.Combine(target.Path, folder)); copy++)
        {
            folder = Path.Combine(artistFolder, $"{albumFolder} ({copy})");
        }

        return folder;
    }

    private async Task<string?> ForgetAtProviderAsync(DownloadRow row, CancellationToken cancellationToken)
    {
        if (row.ProviderDownloadId is null || providers.Find(row.ProviderId) is not { } provider)
        {
            return null;
        }

        try
        {
            await provider.ForgetAsync(row.ProviderDownloadId, cancellationToken).ConfigureAwait(false);
            return null;
        }
        catch (ProviderException unreachable)
        {
            return ProviderText.Clean($"Filed; the provider could not be told to forget it: {unreachable.Message}");
        }
    }

    private async Task<bool> IsWantedAsync(Guid id, CancellationToken cancellationToken) =>
        await store.FindAsync(id, cancellationToken).ConfigureAwait(false) is { State: DownloadState.Fetching };

    private async Task FailAsync(DownloadRow row, string message, CancellationToken cancellationToken)
    {
        // A failure while filing leaves the files where they are: some are in the library already, and
        // the rest are all that is left of the download. Anything else is cleared away before the failure
        // is shown, so a person who sees it finds nothing left behind.
        if (row.State != DownloadState.Filing)
        {
            await AbandonAsync(row, cancellationToken).ConfigureAwait(false);
        }

        await store.EndAsync(row.Id, DownloadState.Failed, ProviderText.Clean(message), cancellationToken).ConfigureAwait(false);
        await TellAsync($"Could not download {row.Title} by {row.Artist}: {ProviderText.Clean(message)}", row, cancellationToken).ConfigureAwait(false);
    }

    private Task TellAsync(string sentence, DownloadRow row, CancellationToken cancellationToken) =>
        log.AppendAsync(
            new NewEvent("Acquisition", sentence, row.TrackIds is { } tracks ? new Dictionary<string, long> { ["tracks"] = tracks.Length } : new Dictionary<string, long>()),
            cancellationToken);

    /// <summary>
    /// The download is no longer being fetched: cancelled, which clears what it fetched, or paused or
    /// resumed, which keeps it.
    /// </summary>
    private async Task StopAsync(DownloadRow row, CancellationToken cancellationToken)
    {
        if (await store.FindAsync(row.Id, cancellationToken).ConfigureAwait(false) is { State: not DownloadState.Cancelled })
        {
            return;
        }

        await AbandonAsync(row, cancellationToken).ConfigureAwait(false);
    }

    private async Task AbandonAsync(DownloadRow row, CancellationToken cancellationToken) =>
        await Abandon.OfAsync(
            await store.FindAsync(row.Id, cancellationToken).ConfigureAwait(false) ?? row,
            providers,
            inbox,
            store,
            cancellationToken).ConfigureAwait(false);

    private RootFolder TargetRoot()
    {
        var target = options.TargetRootId is { } id
            ? roots.Roots.FirstOrDefault(root => root.Id == id)
            : roots.Roots.Count > 0 ? roots.Roots[0] : null;
        return target ?? throw new InvalidOperationException("Acquisition:TargetRootId names no music root, and there is none to default to.");
    }

    private void EnsureInboxIsOutside()
    {
        if (string.IsNullOrWhiteSpace(options.InboxPath))
        {
            throw new InvalidOperationException("Acquisition:InboxPath is not set.");
        }

        var inboxPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(options.InboxPath));
        foreach (var root in roots.Roots)
        {
            var rootPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root.Path));
            if (IsWithin(inboxPath, rootPath) || IsWithin(rootPath, inboxPath))
            {
                throw new InvalidOperationException($"Acquisition:InboxPath lies in or around the music root {root.Id}: a scan would index albums still arriving.");
            }

            if (options.ReplacedPath != "" && IsAround(Path.GetFullPath(options.ReplacedPath), rootPath))
            {
                throw new InvalidOperationException($"Acquisition:ReplacedPath lies in or around the music root {root.Id}: a scan would index what was replaced.");
            }
        }
    }

    private static bool IsAround(string path, string folder)
    {
        path = Path.TrimEndingDirectorySeparator(path);
        return IsWithin(path, folder) || IsWithin(folder, path);
    }

    private static bool IsWithin(string path, string folder) =>
        path.Equals(folder, StringComparison.Ordinal) || path.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.Ordinal);
}
