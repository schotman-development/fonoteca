using Fonoteca.Api.Library;
using Fonoteca.Data;
using Fonoteca.Domain.Catalogue;
using Microsoft.EntityFrameworkCore;

namespace Fonoteca.Api.Subsonic;

/// <summary>
/// What sounds like what: <c>getSonicSimilarTracks</c> and <c>findSonicPath</c>
/// (OpenSubsonic's <c>sonicSimilarity</c>, version 1), the core
/// <c>getSimilarSongs</c> and <c>getSimilarSongs2</c>, and an artist's
/// <c>similarArtist</c> (in <c>ArtistInfoAsync</c>).
/// </summary>
/// <remarks>
/// <b>All of it is the vectors the analyse pass stored</b> (ADR 0022), ranked
/// per request by <see cref="SonicLibrary"/> and never cached. A song with no
/// vector, or an artist none of whose songs has one, answers an empty list:
/// the pass has not reached it, which is not a client's mistake. Only an id
/// that names nothing held is error 70.
///
/// <b>Measured on 100,000 synthetic 1280-number vectors</b> (ADR 0022): a
/// request is about 3 s, nearly all of it decoding the vectors, which
/// <see cref="SonicLibrary"/> reads in four parts at once and never holds.
///
/// <b>ponytail: the ceiling.</b> <c>getSonicSimilarTracks</c> and
/// <c>getSimilarSongs</c> are one read each. <c>findSonicPath</c> is one read
/// for all its steps, not a walk, and is capped at <see cref="MaxPathLength"/>
/// songs because each step costs a dot product per song held; a walk that
/// re-read per step would be that many requests. <c>similarArtist</c> sums
/// every artist's centroid in one read, so it holds 10 KB per artist for the
/// request. Past a few hundred thousand files an approximate index (pgvector,
/// a dependency to ask about) replaces the scan; nothing above this file
/// would change.
/// </remarks>
public static partial class SubsonicEndpoints
{
    /// <summary>The songs in a path when the client does not say, and the most it may ask for.</summary>
    private const int MaxPathLength = 25;

    private const int DefaultSonicCount = 10;
    private const int DefaultSimilarSongsCount = 50;
    private const int DefaultSimilarArtistsCount = 20;

    /// <summary>Places a similarity is sent to.</summary>
    private const int SimilarityDecimals = 4;

    private static async Task<IResult> GetSonicSimilarTracks(
        HttpContext http,
        FonotecaDbContext db,
        CancellationToken cancellationToken)
    {
        if (SubsonicIds.AsSong(Text(http, "id")) is not { } fileId)
        {
            return SubsonicResult.Error(70, "No such song.");
        }

        var matches = await NeighboursOfSongAsync(db, fileId, Number(http, "count", DefaultSonicCount, MaxListSize), cancellationToken)
            .ConfigureAwait(false);

        return matches is null
            ? SubsonicResult.Error(70, "No such song.")
            : SubsonicResult.OkList("sonicMatch", matches, WriteSonicMatch);
    }

    private static async Task<IResult> GetSimilarSongs(
        HttpContext http,
        FonotecaDbContext db,
        CancellationToken cancellationToken)
    {
        if (SubsonicIds.AsSong(Text(http, "id")) is not { } fileId)
        {
            return SubsonicResult.Error(70, "No such song.");
        }

        var matches = await NeighboursOfSongAsync(db, fileId, Number(http, "count", DefaultSimilarSongsCount, MaxListSize), cancellationToken)
            .ConfigureAwait(false);

        return matches is null
            ? SubsonicResult.Error(70, "No such song.")
            : SubsonicResult.Ok("similarSongs", root => root.Children("song", matches.Select(match => match.Song), WriteSong));
    }

    /// <summary>Songs that sound like an artist's, the artist's own left out.</summary>
    private static async Task<IResult> GetSimilarSongs2(
        HttpContext http,
        FonotecaDbContext db,
        CancellationToken cancellationToken)
    {
        if (SubsonicIds.AsArtist(Text(http, "id")) is not { } artistId
            || !await SonicLibrary.IsHeldAsync(db, artistId, cancellationToken).ConfigureAwait(false))
        {
            return SubsonicResult.Error(70, "No such artist.");
        }

        var count = Number(http, "count", DefaultSimilarSongsCount, MaxListSize);
        var songs = new List<(Song Song, double Similarity)>();

        if (await SonicLibrary.ModelOfArtistAsync(db, artistId, cancellationToken).ConfigureAwait(false) is { } model
            && await SonicLibrary.CentroidOfArtistAsync(db, artistId, model, cancellationToken).ConfigureAwait(false) is { } centroid)
        {
            var own = await SonicLibrary.FilesOfArtistAsync(db, artistId, cancellationToken).ConfigureAwait(false);
            var nearest = await SonicLibrary.NearestAsync(db, model, centroid, count, own, cancellationToken).ConfigureAwait(false);
            songs = await MatchesAsync(db, nearest, cancellationToken).ConfigureAwait(false);
        }

        return SubsonicResult.Ok("similarSongs2", root => root.Children("song", songs.Select(match => match.Song), WriteSong));
    }

    /// <summary>
    /// The songs along the way from one song to another, both ends included, as
    /// the extension requires; empty where either has no vector.
    /// </summary>
    /// <remarks>
    /// A <c>similarity</c> here is each song's to the first one. A <c>count</c> of
    /// 1 still answers both ends, two songs, because the extension requires them.
    /// </remarks>
    private static async Task<IResult> FindSonicPath(
        HttpContext http,
        FonotecaDbContext db,
        CancellationToken cancellationToken)
    {
        if (Text(http, "startSongId") is null || Text(http, "endSongId") is null)
        {
            return SubsonicResult.Error(10, "Required parameter is missing: startSongId and endSongId.");
        }

        if (SubsonicIds.AsSong(Text(http, "startSongId")) is not { } startId
            || SubsonicIds.AsSong(Text(http, "endSongId")) is not { } endId
            || !await SonicLibrary.IsHeldAsync(db, startId, cancellationToken).ConfigureAwait(false)
            || !await SonicLibrary.IsHeldAsync(db, endId, cancellationToken).ConfigureAwait(false))
        {
            return SubsonicResult.Error(70, "No such song.");
        }

        var length = Math.Max(2, Number(http, "count", MaxPathLength, MaxPathLength));
        var matches = new List<(Song Song, double Similarity)>();

        if (await SonicLibrary.OfSongAsync(db, startId, cancellationToken).ConfigureAwait(false) is { } start
            && await SonicLibrary.OfSongAsync(db, endId, cancellationToken).ConfigureAwait(false) is { } end
            && start.Model == end.Model)
        {
            matches = await PathAsync(db, (startId, start), (endId, end), length, cancellationToken).ConfigureAwait(false);
        }

        return SubsonicResult.OkList("sonicMatch", matches, WriteSonicMatch);
    }

    private static async Task<List<(Song Song, double Similarity)>> PathAsync(
        FonotecaDbContext db,
        (MediaFileId Id, SonicLibrary.Heard Heard) start,
        (MediaFileId Id, SonicLibrary.Heard Heard) end,
        int length,
        CancellationToken cancellationToken)
    {
        var sameSong = start.Id == end.Id;

        var excluded = (await SonicLibrary.CopiesOfAsync(db, start.Id, start.Heard.Recording, cancellationToken).ConfigureAwait(false))
            .Union(await SonicLibrary.CopiesOfAsync(db, end.Id, end.Heard.Recording, cancellationToken).ConfigureAwait(false))
            .ToHashSet();

        IReadOnlyList<MediaFileId> between = sameSong
            ? []
            : await SonicLibrary.PathAsync(db, start.Heard.Model, start.Heard.Vector, end.Heard.Vector, length - 2, excluded, cancellationToken)
                .ConfigureAwait(false);

        List<MediaFileId> order = [start.Id, .. between];
        if (!sameSong) order.Add(end.Id);

        var vectors = await SonicLibrary.VectorsOfAsync(db, order, cancellationToken).ConfigureAwait(false);
        var ranked = order
            .Where(vectors.ContainsKey)
            .Select(id => new SonicSimilarity.Neighbour<MediaFileId>(id, SonicSimilarity.Cosine(start.Heard.Vector, vectors[id])))
            .ToList();

        return await MatchesAsync(db, ranked, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The songs nearest a song, or null where the song is not held; empty where it has no vector.</summary>
    private static async Task<List<(Song Song, double Similarity)>?> NeighboursOfSongAsync(
        FonotecaDbContext db,
        MediaFileId file,
        int count,
        CancellationToken cancellationToken)
    {
        if (await SonicLibrary.OfSongAsync(db, file, cancellationToken).ConfigureAwait(false) is not { } heard)
        {
            return await SonicLibrary.IsHeldAsync(db, file, cancellationToken).ConfigureAwait(false) ? [] : null;
        }

        var copies = await SonicLibrary.CopiesOfAsync(db, file, heard.Recording, cancellationToken).ConfigureAwait(false);
        var nearest = await SonicLibrary.NearestAsync(db, heard.Model, heard.Vector, count, copies, cancellationToken).ConfigureAwait(false);

        return await MatchesAsync(db, nearest, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The ranked files as songs, in the order they were ranked.</summary>
    private static async Task<List<(Song Song, double Similarity)>> MatchesAsync(
        FonotecaDbContext db,
        IReadOnlyList<SonicSimilarity.Neighbour<MediaFileId>> ranked,
        CancellationToken cancellationToken)
    {
        if (ranked.Count == 0) return [];

        var ids = ranked.Select(match => match.Key).ToList();
        var songs = (await SongsAsync(db, db.MediaFiles.AsNoTracking().Where(file => ids.Contains(file.Id)), cancellationToken).ConfigureAwait(false))
            .ToDictionary(song => SubsonicIds.AsSong(song.Id)!.Value);

        return ranked
            .Where(match => songs.ContainsKey(match.Key))
            .Select(match => (songs[match.Key], Math.Round(Math.Clamp(match.Cosine, 0, 1), SimilarityDecimals)))
            .ToList();
    }

    private static void WriteSonicMatch(ISubsonicWriter writer, (Song Song, double Similarity) match)
    {
        writer.Attr("similarity", match.Similarity);
        writer.Child("entry", entry => WriteSong(entry, match.Song));
    }

    /// <summary>The artists whose centroid is nearest this artist's, nearest first; empty where it has none.</summary>
    private static async Task<IReadOnlyList<SubsonicArtist>> SimilarArtistsAsync(
        FonotecaDbContext db,
        ArtistId artist,
        int count,
        CancellationToken cancellationToken)
    {
        if (count <= 0
            || await SonicLibrary.ModelOfArtistAsync(db, artist, cancellationToken).ConfigureAwait(false) is not { } model)
        {
            return [];
        }

        var centroids = await SonicLibrary.CentroidsAsync(db, model, cancellationToken).ConfigureAwait(false);
        if (!centroids.TryGetValue(artist, out var own)) return [];

        var closest = new SonicScans.Closest<ArtistId>(own, count);
        foreach (var (other, centroid) in centroids.Where(pair => pair.Key != artist))
        {
            closest.Offer(other, centroid);
        }

        var ranked = closest.Result().Select(match => match.Key).ToList();
        var albums = await AlbumsAsync(db, artist: null, cancellationToken).ConfigureAwait(false);
        var described = (await ArtistsOfAsync(db, albums, cancellationToken, ranked).ConfigureAwait(false))
            .ToDictionary(row => row.Id);

        return ranked.Where(described.ContainsKey).Select(id => described[id]).ToList();
    }
}
