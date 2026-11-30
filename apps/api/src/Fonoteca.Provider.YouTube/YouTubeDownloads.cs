using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.RegularExpressions;
using Fonoteca.Download.Contract;

namespace Fonoteca.Provider.YouTube;

/// <summary>
/// A download's preparation: yt-dlp fetches each track into the work directory,
/// where Fonoteca then reads the files.
/// </summary>
/// <remarks>
/// <para>
/// The directory is the state. <c>request.json</c> names the tracks, a
/// <c>.done</c> or <c>.failed</c> marker beside a track says how it ended, and
/// the rest is yet to be done — so a restart loses nothing, and a status read
/// that finds unfinished tracks with nobody working on them starts the work
/// again. A marker is written after the audio is whole, never before.
/// </para>
/// <para>
/// The audio is taken as YouTube serves it (<c>--audio-format best</c> copies
/// the stream, only the container changes), so a lossy source is never made
/// lossier by being encoded again.
/// </para>
/// </remarks>
internal sealed partial class YouTubeDownloads(
    YtDlp ytDlp, YouTubeCatalogue catalogue, YouTubeSettings settings, ILogger<YouTubeDownloads> log)
{
    private const string RequestFile = "request.json";
    private const string DoneSuffix = ".done";
    private const string FailedSuffix = ".failed";
    private const int LongestReason = 300;

    private static readonly TimeSpan TrackTimeout = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan KeepAbandoned = TimeSpan.FromDays(7);

    private readonly ConcurrentDictionary<string, CancellationTokenSource> working = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, Task> tasks = new(StringComparer.Ordinal);

    private static readonly TimeSpan ShutdownGrace = TimeSpan.FromSeconds(10);

    [GeneratedRegex("^[0-9a-f]{32}$")]
    private static partial Regex DownloadIdPattern();

    [GeneratedRegex("^[a-z0-9]{2,5}$")]
    private static partial Regex ExtensionPattern();

    [LoggerMessage(Level = LogLevel.Error, Message = "Download {Id} stopped.")]
    private static partial void Stopped(ILogger log, Exception cause, string id);

    [LoggerMessage(Level = LogLevel.Warning, Message = "yt-dlp unavailable for {Track}: {Reason}")]
    private static partial void Unavailable(ILogger log, string track, string reason);

    private sealed record Request(string AlbumId, IReadOnlyList<RequestedTrack>? Tracks);

    private sealed record RequestedTrack(string Id, bool Available);

    public async Task<string?> StartAsync(StartDownloadBody body, CancellationToken cancellationToken)
    {
        await catalogue.EnsureRunnableAsync(cancellationToken).ConfigureAwait(false);

        if (await catalogue.AlbumAsync(body.AlbumId, cancellationToken).ConfigureAwait(false) is not { } album) return null;

        var tracks = album.Tracks
            .Where(track => body.TrackIds is null || body.TrackIds.Contains(track.Id))
            .Select(track => new RequestedTrack(track.Id, track.Available))
            .ToList();

        var id = Guid.NewGuid().ToString("N");
        var directory = Directory.CreateDirectory(DirectoryOf(id));

        await File.WriteAllTextAsync(
            Path.Combine(directory.FullName, RequestFile),
            JsonSerializer.Serialize(new Request(body.AlbumId, tracks), ContractJson.Options),
            cancellationToken).ConfigureAwait(false);

        Work(id);

        return id;
    }

    public DownloadStatusBody? Status(string id)
    {
        if (ReadRequest(id) is not { } request) return null;

        var directory = DirectoryOf(id);

        // A track still being fetched is not listed: the contract has no state for it.
        var tracks = request.Tracks!.Select(track => TrackStatus(directory, track)).OfType<DownloadTrackBody>().ToList();

        if (tracks.Count < request.Tracks!.Count)
        {
            Work(id);

            return new DownloadStatusBody(DownloadStates.Preparing, (double)tracks.Count / request.Tracks.Count, null, tracks);
        }

        var anyReady = tracks.Any(track => track.State == TrackStates.Ready);

        return new DownloadStatusBody(
            anyReady ? DownloadStates.Ready : DownloadStates.Failed,
            1,
            anyReady ? null : "YouTube Music gave none of the tracks.",
            tracks);
    }

    /// <summary>The finished track's file, or null when it is not (yet) on offer.</summary>
    public FileInfo? Track(string id, string trackId)
    {
        if (!DownloadIdPattern().IsMatch(id) || !YouTubeAlbums.Id().IsMatch(trackId)) return null;

        return Finished(DirectoryOf(id), trackId)?.File;
    }

    /// <summary>
    /// A track is finished only when its marker names a sane extension and the audio
    /// is there: a marker hand-edited, cut short or left over from a deleted file
    /// is not an answer, and the track is fetched again.
    /// </summary>
    private static (FileInfo File, string Extension)? Finished(string directory, string trackId)
    {
        var marker = Path.Combine(directory, trackId + DoneSuffix);

        if (!File.Exists(marker)) return null;

        var extension = File.ReadAllText(marker).Trim();

        if (!ExtensionPattern().IsMatch(extension)) return null;

        var file = new FileInfo(Path.Combine(directory, $"{trackId}.{extension}"));

        // A link is somebody else's file: its length is the link's, not the audio's.
        return file.Exists && file.LinkTarget is null ? (file, extension) : null;
    }

    /// <summary>
    /// Stops every fetch, and with it the yt-dlp processes: a provider that goes
    /// down gracefully leaves nothing running for its successor to collide with.
    /// </summary>
    /// <remarks>A provider killed outright cannot do this; a yt-dlp left over then ends on its own.</remarks>
    public void StopAll()
    {
        foreach (var source in working.Values.ToArray()) source.Cancel();

        // Cancelling is not stopping: the process is killed on the way out of the run,
        // and the host must not exit before that happens.
        Task.WhenAll(tasks.Values.ToArray()).Wait(ShutdownGrace);
    }

    public void Forget(string id)
    {
        if (!DownloadIdPattern().IsMatch(id)) return;

        if (working.TryRemove(id, out var running))
        {
            try
            {
                running.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // The download finished in the same instant; there is nothing left to stop.
            }
        }

        // yt-dlp must be dead before its directory goes, or it writes into a folder being deleted.
        if (tasks.TryGetValue(id, out var task)) task.Wait(ShutdownGrace);

        if (Directory.Exists(DirectoryOf(id))) Directory.Delete(DirectoryOf(id), recursive: true);
    }

    /// <summary>Removes what nobody came back for, once at start.</summary>
    public void SweepAbandoned()
    {
        var work = new DirectoryInfo(settings.WorkPath);

        // A work path that is a link is somebody else's directory.
        if (!work.Exists || work.LinkTarget is not null) return;

        foreach (var directory in work.EnumerateDirectories())
        {
            if (directory.LinkTarget is null && DownloadIdPattern().IsMatch(directory.Name) && DateTime.UtcNow - LastTouched(directory) > KeepAbandoned)
            {
                directory.Delete(recursive: true);
            }
        }
    }

    /// <summary>The newest write in the directory or under it, links left out: a track written yesterday keeps its download, a link into somewhere else does not.</summary>
    private static DateTime LastTouched(DirectoryInfo directory) =>
        directory.EnumerateFileSystemInfos("*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint })
            .Select(entry => entry.LastWriteTimeUtc)
            .Append(directory.LastWriteTimeUtc)
            .Max();

    private string DirectoryOf(string id) => Path.Combine(settings.WorkPath, id);

    private Request? ReadRequest(string id)
    {
        if (!DownloadIdPattern().IsMatch(id)) return null;

        var path = Path.Combine(DirectoryOf(id), RequestFile);

        if (!File.Exists(path)) return null;

        // A request.json somebody edited or a crash cut short is no download.
        try
        {
            return JsonSerializer.Deserialize<Request>(File.ReadAllText(path), ContractJson.Options) is { Tracks: not null } request
                && request.Tracks.All(track => track is not null && YouTubeAlbums.Id().IsMatch(track.Id ?? string.Empty))
                    ? request
                    : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static DownloadTrackBody? TrackStatus(string directory, RequestedTrack track)
    {
        if (!track.Available) return new DownloadTrackBody(track.Id, TrackStates.Skipped, "YouTube Music has no audio for this track.", null, null, null);

        var failed = Path.Combine(directory, track.Id + FailedSuffix);

        if (Finished(directory, track.Id) is var (file, extension))
        {
            return new DownloadTrackBody(track.Id, TrackStates.Ready, null, extension, file.Length, YouTubeAlbums.Claimed);
        }

        return File.Exists(failed)
            ? new DownloadTrackBody(track.Id, TrackStates.Failed, File.ReadAllText(failed), null, null, null)
            : null;
    }

    private void Work(string id)
    {
        var source = new CancellationTokenSource();

        if (!working.TryAdd(id, source))
        {
            source.Dispose();
            return;
        }

        tasks[id] = Task.Run(() => WorkAsync(id, source), CancellationToken.None);
    }

    private async Task WorkAsync(string id, CancellationTokenSource source)
    {
        try
        {
            var request = ReadRequest(id);

            if (request is null) return;

            var directory = DirectoryOf(id);

            foreach (var track in request.Tracks!.Where(track => track.Available))
            {
                source.Token.ThrowIfCancellationRequested();

                if (Finished(directory, track.Id) is not null || File.Exists(Path.Combine(directory, track.Id + FailedSuffix))) continue;

                await FetchAsync(directory, track.Id, source.Token).ConfigureAwait(false);
                await Task.Delay(settings.TrackDelayMs, source.Token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // Forgotten: the directory is gone with it.
        }
        catch (Exception cause)
        {
            Stopped(log, cause, id);
        }
        finally
        {
            working.TryRemove(id, out _);
            tasks.TryRemove(id, out _);
            source.Dispose();
        }
    }

    private async Task FetchAsync(string directory, string trackId, CancellationToken cancellationToken)
    {
        YtDlpResult result;

        try
        {
            result = await ytDlp.RunAsync(
                [
                    "-f", "bestaudio", "-x", "--audio-format", "best", "--embed-metadata",
                    "--no-playlist", "--no-progress", "--no-warnings",
                    "-o", Path.Combine(directory, trackId + ".%(ext)s"),
                    "--print", "after_move:filepath",
                    YouTubeAlbums.TrackUrl(trackId),
                ],
                TrackTimeout,
                cancellationToken).ConfigureAwait(false);
        }
        catch (YtDlpUnavailableException cause)
        {
            // Not the track's fault, so no marker: the next status read tries again.
            Unavailable(log, trackId, cause.Message);
            return;
        }

        var extension = result.ExitCode == 0 ? Path.GetExtension(result.Output.Trim()).TrimStart('.') : string.Empty;

        if (ExtensionPattern().IsMatch(extension) && IsPlainFile(Path.Combine(directory, $"{trackId}.{extension}")))
        {
            await File.WriteAllTextAsync(Path.Combine(directory, trackId + DoneSuffix), extension, cancellationToken).ConfigureAwait(false);
            return;
        }

        await File.WriteAllTextAsync(Path.Combine(directory, trackId + FailedSuffix), Reason(result), cancellationToken).ConfigureAwait(false);
    }

    private static bool IsPlainFile(string path)
    {
        var file = new FileInfo(path);

        return file.Exists && file.LinkTarget is null;
    }

    private static string Reason(YtDlpResult result)
    {
        var line = result.Error.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .LastOrDefault(text => text.StartsWith("ERROR:", StringComparison.Ordinal));

        var reason = line ?? $"yt-dlp exited {result.ExitCode} without a file.";

        return reason.Length <= LongestReason ? reason : reason[..LongestReason];
    }
}
