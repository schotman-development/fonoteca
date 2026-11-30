using System.Text.Json;
using System.Text.RegularExpressions;
using Fonoteca.Download.Contract;

namespace Fonoteca.Provider.Torrent;

/// <summary>
/// A download is a torrent in the client, found again by a tag, and a small
/// state file saying which tracks were asked for.
/// </summary>
/// <remarks>
/// Nothing is in memory, so a restart of this provider or of qBittorrent
/// resumes. Forgetting a download takes the tag off and leaves the torrent
/// seeding: what Fonoteca copies out of the downloads directory is not the
/// last copy the swarm needs.
/// </remarks>
internal sealed partial class TorrentDownloads(TorrentCatalogue catalogue, ITorrentClient client, TorrentSettings settings) : IDisposable
{
    private const string TagPrefix = "fonoteca-";

    // One add at a time, so two requests for one album cannot both find the client empty and both add.
    private readonly SemaphoreSlim adding = new(1, 1);

    private sealed record Request(string AlbumId, string Title, IReadOnlyList<string>? TrackIds);

    public void Dispose() => adding.Dispose();

    public static bool IsDownloadId(string id) => DownloadId().IsMatch(id);

    public static bool IsTrackId(string? id) => id is not null && TrackId().IsMatch(id);

    /// <summary>The id of the new download, or null where the album is not one this provider offered.</summary>
    public async Task<string?> StartAsync(StartDownloadBody body, CancellationToken cancellationToken)
    {
        await catalogue.EnsureRunnableAsync(cancellationToken).ConfigureAwait(false);

        if (catalogue.Result(body.AlbumId) is not { } result) return null;

        var file = await catalogue.FileAsync(result, cancellationToken).ConfigureAwait(false);

        if (file is null && result.MagnetUrl is null) return null;

        var id = Guid.NewGuid().ToString("N");

        await adding.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            await client.AddAsync(result, file, TagPrefix + id, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            adding.Release();
        }

        Directory.CreateDirectory(settings.StatePath);
        await File.WriteAllTextAsync(StateFile(id), JsonSerializer.Serialize(new Request(result.InfoHash, result.Title, body.TrackIds), ContractJson.Options), cancellationToken)
            .ConfigureAwait(false);

        return id;
    }

    public async Task<DownloadStatusBody?> StatusAsync(string id, CancellationToken cancellationToken)
    {
        if (await FindAsync(id, cancellationToken).ConfigureAwait(false) is not var (request, torrent)) return null;

        if (torrent is null)
        {
            return new DownloadStatusBody(DownloadStates.Failed, 0, "qBittorrent no longer holds this torrent.", []);
        }

        if (torrent.Failed) return new DownloadStatusBody(DownloadStates.Failed, torrent.Progress, $"qBittorrent reports {torrent.State}.", []);

        if (!torrent.Complete) return new DownloadStatusBody(DownloadStates.Preparing, torrent.Progress, Describe(torrent.State), []);

        var tracks = await TracksAsync(torrent.Hash, cancellationToken).ConfigureAwait(false);
        var wanted = request.TrackIds is { Count: > 0 }
            ? request.TrackIds.Distinct().ToList()
            : tracks.Select(track => track.Id).ToList();

        var quality = ReleaseName.Parse(request.Title).Quality;

        var bodies = wanted
            .Select(wantedId => tracks.FirstOrDefault(track => track.Id == wantedId) is not { } track
                ? new DownloadTrackBody(wantedId, TrackStates.Skipped, "The torrent holds no such track.", null, null, null)
                : OnDisk(track) is null
                    ? new DownloadTrackBody(track.Id, TrackStates.Failed, "The file is not on disk as the client reports it.", null, null, null)
                    : new DownloadTrackBody(track.Id, TrackStates.Ready, null, track.Extension, track.SizeBytes, quality))
            .ToList();

        return bodies.Any(body => body.State == TrackStates.Ready)
            ? new DownloadStatusBody(DownloadStates.Ready, 1, null, bodies)
            : new DownloadStatusBody(DownloadStates.Failed, 1, "The torrent holds no audio to fetch.", bodies);
    }

    /// <summary>The track's file, only where the torrent is complete and the file is a plain one inside the downloads directory.</summary>
    public async Task<FileInfo?> TrackAsync(string id, string trackId, CancellationToken cancellationToken)
    {
        if (await FindAsync(id, cancellationToken).ConfigureAwait(false) is not var (request, torrent)
            || torrent is not { Complete: true })
        {
            return null;
        }

        var tracks = await TracksAsync(torrent.Hash, cancellationToken).ConfigureAwait(false);

        if (tracks.FirstOrDefault(track => track.Id == trackId) is not { } track
            || (request.TrackIds is { Count: > 0 } && !request.TrackIds.Contains(trackId)))
        {
            return null;
        }

        return OnDisk(track);
    }

    /// <summary>A track's file where it is a plain one of exactly the size the client reports: a FIFO, a link or a file still changing is not served.</summary>
    private FileInfo? OnDisk(TorrentTrack track) =>
        PlainFileUnder(settings.DownloadsPath, track.Path) is { } file && track.SizeBytes > 0 && file.Length == track.SizeBytes ? file : null;

    public async Task ForgetAsync(string id, CancellationToken cancellationToken)
    {
        if (!IsDownloadId(id)) return;

        var tagged = await client.FindAsync(TagPrefix + id, cancellationToken).ConfigureAwait(false);

        if (tagged is not null) await client.UntagAsync(tagged.Hash, TagPrefix + id, cancellationToken).ConfigureAwait(false);

        // Something that is not a file under that name is not ours to remove or to fail on.
        if (File.Exists(StateFile(id))) File.Delete(StateFile(id));
    }

    /// <summary>A path the client reports, made a real file only if nothing on the way is a link and it stays under <paramref name="root"/>.</summary>
    internal static FileInfo? PlainFileUnder(string root, string relativePath)
    {
        var rootPath = Path.GetFullPath(root);
        var full = Path.GetFullPath(Path.Combine(rootPath, relativePath));

        if (!full.StartsWith(rootPath.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.Ordinal)) return null;

        // Lexical containment is not containment: a link in the chain leads anywhere.
        var walk = new DirectoryInfo(rootPath);

        foreach (var segment in Path.GetRelativePath(rootPath, full).Split(Path.DirectorySeparatorChar))
        {
            var next = Path.Combine(walk.FullName, segment);

            if (new FileInfo(next).LinkTarget is not null) return null;

            walk = new DirectoryInfo(next);
        }

        var file = new FileInfo(full);

        return file.Exists ? file : null;
    }

    private async Task<(Request, TorrentState?)?> FindAsync(string id, CancellationToken cancellationToken)
    {
        if (!IsDownloadId(id) || ReadRequest(id) is not { } request) return null;

        return (request, await client.FindAsync(TagPrefix + id, cancellationToken).ConfigureAwait(false));
    }

    private async Task<IReadOnlyList<TorrentTrack>> TracksAsync(string hash, CancellationToken cancellationToken) =>
        TorrentTracks.Of(await client.FilesAsync(hash, cancellationToken).ConfigureAwait(false));

    private Request? ReadRequest(string id)
    {
        var path = StateFile(id);

        if (!File.Exists(path)) return null;

        // A state file somebody edited or a crash cut short is no download.
        try
        {
            return JsonSerializer.Deserialize<Request>(File.ReadAllText(path), ContractJson.Options) is { } request
                && TorrentCatalogue.IsInfoHash(request.AlbumId)
                && !string.IsNullOrWhiteSpace(request.Title)
                && (request.TrackIds?.All(IsTrackId) ?? true)
                    ? request
                    : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private string StateFile(string id) => Path.Combine(settings.StatePath, id + ".json");

    private static string Describe(string state) =>
        state switch
        {
            "metaDL" or "forcedMetaDL" => "Fetching the torrent's details",
            "downloading" or "forcedDL" or "queuedDL" or "allocating" => "Downloading",
            "stalledDL" => "Stalled: nobody is sending",
            "checkingDL" or "checkingResumeData" => "Checking",
            _ => "Waiting for the torrent client",
        };

    [GeneratedRegex(@"^[0-9a-f]{32}\z")]
    private static partial Regex DownloadId();

    [GeneratedRegex(@"^t\d{1,5}\z")]
    private static partial Regex TrackId();
}
