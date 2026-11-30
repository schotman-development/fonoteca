using System.Globalization;
using System.Text.RegularExpressions;
using Fonoteca.Download.Contract;
using Microsoft.Extensions.Caching.Memory;

namespace Fonoteca.Provider.Torrent;

/// <summary>Torrents as the contract's albums: an indexer's results, named by what their release name claims.</summary>
/// <remarks>
/// A result is kept for an hour by its info hash, which is the album id: a
/// result's download link may carry the indexer's key, so it is looked up here
/// and never sent out. The track list comes from the <c>.torrent</c> file, and
/// is empty for a result that only has a magnet link.
/// </remarks>
internal sealed partial class TorrentCatalogue(ITorrentIndexer indexer, ITorrentClient client, TorrentSettings settings, IMemoryCache cache)
{
    public const string ProviderId = "torrent";

    private static readonly TimeSpan KeepResults = TimeSpan.FromHours(1);
    private static readonly TimeSpan KeepProblem = TimeSpan.FromMinutes(1);
    private const int LongestQuery = 200;

    private sealed record KeptFile(byte[]? Bytes);

    public static bool IsInfoHash(string? id) => id is not null && InfoHash().IsMatch(id);

    public async Task<ProviderInfo> InfoAsync(CancellationToken cancellationToken)
    {
        var problem = await cache.GetOrCreateAsync("problem", async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = KeepProblem;

            return await indexer.ProblemAsync(cancellationToken).ConfigureAwait(false)
                ?? await client.ProblemAsync(cancellationToken).ConfigureAwait(false);
        }).ConfigureAwait(false);

        return new ProviderInfo(ProviderId, "Torrent", "1", DescribesAlbums: false, Configured: problem is null, CanDownload: problem is null, problem);
    }

    /// <summary>Throws when the client cannot take a torrent, so a download is refused up front rather than accepted and stalled.</summary>
    public async Task EnsureRunnableAsync(CancellationToken cancellationToken)
    {
        cache.Remove("problem");

        if (await client.ProblemAsync(cancellationToken).ConfigureAwait(false) is { } problem)
        {
            throw new TorrentUnavailableException(problem);
        }
    }

    public async Task<IReadOnlyList<AlbumSummaryBody>> SearchAsync(string query, int limit, CancellationToken cancellationToken)
    {
        var trimmed = query.Trim();
        var results = await indexer.SearchAsync(trimmed[..Math.Min(trimmed.Length, LongestQuery)], Math.Min(limit, settings.SearchResults), cancellationToken)
            .ConfigureAwait(false);

        foreach (var result in results) cache.Set(Key(result.InfoHash), result, KeepResults);

        return [.. results.Take(limit).Select(result => Summary(result, trackCount: null))];
    }

    public async Task<AlbumBody?> AlbumAsync(string id, CancellationToken cancellationToken)
    {
        if (Result(id) is not { } result) return null;

        var file = await FileAsync(result, cancellationToken).ConfigureAwait(false);
        var tracks = file is null ? [] : TorrentTracks.Of(Bencode.Files(file) ?? []);

        return Album(result, tracks);
    }

    /// <summary>What an earlier search returned for this id, or null: an id nobody searched for is not on offer.</summary>
    public TorrentResult? Result(string id) =>
        IsInfoHash(id) && cache.TryGetValue(Key(id), out TorrentResult? result) ? result : null;

    public async Task<byte[]?> FileAsync(TorrentResult result, CancellationToken cancellationToken)
    {
        if (cache.TryGetValue(FileKey(result.InfoHash), out KeptFile? kept)) return kept!.Bytes;

        var bytes = await indexer.TorrentFileAsync(result, cancellationToken).ConfigureAwait(false);

        // The id promised this torrent; an indexer handing over another is no file at all.
        if (bytes is not null && Bencode.InfoHash(bytes) != result.InfoHash) bytes = null;

        // A result with no file is remembered too, or every look at it asks the indexer again.
        cache.Set(FileKey(result.InfoHash), new KeptFile(bytes), KeepResults);

        return bytes;
    }

    internal static AlbumSummaryBody Summary(TorrentResult result, int? trackCount)
    {
        var name = ReleaseName.Parse(result.Title);

        return new AlbumSummaryBody(result.InfoHash, name.Album, name.Artist, name.Year, trackCount, null, name.Quality);
    }

    internal static AlbumBody Album(TorrentResult result, IReadOnlyList<TorrentTrack> tracks)
    {
        var name = ReleaseName.Parse(result.Title);

        return new AlbumBody(
            result.InfoHash,
            name.Album,
            name.Artist,
            name.Artist is null ? [] : [name.Artist],
            name.Year?.ToString(CultureInfo.InvariantCulture),
            ReleaseType: null,
            Label: null,
            Barcode: null,
            tracks.Count,
            tracks.Count == 0 ? 1 : tracks.Max(track => track.Disc),
            CoverUrl: null,
            name.Quality,
            [.. tracks.Select(track => new TrackBody(track.Id, track.Disc, track.Position, track.Title, null, null, null, null, null, true))]);
    }

    private static string Key(string hash) => $"result:{hash}";

    private static string FileKey(string hash) => $"file:{hash}";

    [GeneratedRegex(@"^[0-9a-f]{40}\z")]
    private static partial Regex InfoHash();
}
