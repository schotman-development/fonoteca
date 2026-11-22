using System.Data.Common;
using Fonoteca.Data;
using Fonoteca.Domain.Catalogue;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Fonoteca.Api.Library;

/// <summary>
/// The library's sonic vectors, scanned and never held: what is near a song,
/// an artist, or a line between two songs.
/// </summary>
/// <remarks>
/// <b>Every call is one streamed read of the vector column and keeps what its
/// answer needs</b> (<see cref="SonicScans"/>), because the vectors are 5 KB
/// each, half a gigabyte at a hundred thousand files, and a request is no place
/// to hold them. <b>Nothing is cached</b>: the ranking is computed per request
/// from the stored answers, so a rule change needs no second decode and no
/// invalidation. Only vectors of the target's own model are compared.
/// </remarks>
internal static class SonicLibrary
{
    private const int ReadPartitions = 4;

    /// <summary>A file and its vector, the part the query is told to read.</summary>
    private const string SongVectorsSql =
        """
        SELECT "Id", "Embedding" FROM "MediaFiles"
        WHERE "EmbeddingModel" = @model AND "Embedding" IS NOT NULL
          AND get_byte(uuid_send("Id"), 15) % @parts = @part
        """;

    /// <summary>What a song's vector is, and which model made it.</summary>
    internal sealed record Heard(string Model, float[] Vector, RecordingId? Recording);

    /// <summary>A song's own vector, or null where it has none or the file is unknown.</summary>
    internal static async Task<Heard?> OfSongAsync(
        FonotecaDbContext db,
        MediaFileId file,
        CancellationToken cancellationToken)
    {
        var row = await db.MediaFiles
            .AsNoTracking()
            .Where(candidate => candidate.Id == file)
            .Select(candidate => new { candidate.Embedding, candidate.EmbeddingModel, candidate.RecordingId })
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        return row is { Embedding: { } vector, EmbeddingModel: { } model } ? new Heard(model, vector, row.RecordingId) : null;
    }

    /// <summary>Whether a file is held at all, so "no vector" can be told from "no such song".</summary>
    internal static Task<bool> IsHeldAsync(FonotecaDbContext db, MediaFileId file, CancellationToken cancellationToken) =>
        db.MediaFiles.AnyAsync(candidate => candidate.Id == file, cancellationToken);

    /// <summary>Whether an artist is held at all, so "no vectors" can be told from "no such artist".</summary>
    internal static Task<bool> IsHeldAsync(FonotecaDbContext db, ArtistId artist, CancellationToken cancellationToken) =>
        db.Artists.AnyAsync(candidate => candidate.Id == artist, cancellationToken);

    /// <summary>The songs nearest a vector, the excluded ones left out.</summary>
    internal static async Task<IReadOnlyList<SonicSimilarity.Neighbour<MediaFileId>>> NearestAsync(
        FonotecaDbContext db,
        string model,
        float[] target,
        int count,
        IReadOnlySet<MediaFileId> excluded,
        CancellationToken cancellationToken)
    {
        var parts = await ScanAsync(
                db,
                SongVectorsSql,
                model,
                () => new SonicScans.Closest<MediaFileId>(target, count),
                (closest, row) =>
                {
                    var id = new MediaFileId(row.GetGuid(0));
                    if (!excluded.Contains(id)) closest.Offer(id, row.GetFieldValue<float[]>(1));
                },
                cancellationToken)
            .ConfigureAwait(false);

        var all = parts[0];
        foreach (var part in parts.Skip(1)) all.Merge(part);

        return all.Result();
    }

    /// <summary>The songs along the line from one vector to another, each the nearest to its step; the ends are not among them.</summary>
    internal static async Task<IReadOnlyList<MediaFileId>> PathAsync(
        FonotecaDbContext db,
        string model,
        float[] start,
        float[] end,
        int steps,
        IReadOnlySet<MediaFileId> excluded,
        CancellationToken cancellationToken)
    {
        var parts = await ScanAsync(
                db,
                SongVectorsSql,
                model,
                () => new SonicScans.Path<MediaFileId>(start, end, steps),
                (path, row) =>
                {
                    var id = new MediaFileId(row.GetGuid(0));
                    if (!excluded.Contains(id)) path.Offer(id, row.GetFieldValue<float[]>(1));
                },
                cancellationToken)
            .ConfigureAwait(false);

        var all = parts[0];
        foreach (var part in parts.Skip(1)) all.Merge(part);

        return all.Result();
    }

    /// <summary>
    /// Every file that is a copy of <paramref name="song"/>'s recording, itself
    /// included: a song is not like its own other rip.
    /// </summary>
    internal static async Task<HashSet<MediaFileId>> CopiesOfAsync(
        FonotecaDbContext db,
        MediaFileId song,
        RecordingId? recording,
        CancellationToken cancellationToken)
    {
        var copies = recording is { } same
            ? await db.MediaFiles.AsNoTracking()
                .Where(file => file.RecordingId == same)
                .Select(file => file.Id)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false)
            : [];

        return [song, .. copies];
    }

    /// <summary>The files on albums billed to an artist: what their page lists.</summary>
    internal static async Task<HashSet<MediaFileId>> FilesOfArtistAsync(
        FonotecaDbContext db,
        ArtistId artist,
        CancellationToken cancellationToken) =>
        [.. await db.MediaFiles.AsNoTracking()
            .Where(file => file.ReleaseGroup!.Credits.Any(credit => credit.ArtistId == artist))
            .Select(file => file.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false)];

    /// <summary>The model that made most of an artist's vectors, or null where none of their songs has one.</summary>
    internal static Task<string?> ModelOfArtistAsync(FonotecaDbContext db, ArtistId artist, CancellationToken cancellationToken) =>
        db.MediaFiles.AsNoTracking()
            .Where(file => file.EmbeddingModel != null
                && file.ReleaseGroup!.Credits.Any(credit => credit.ArtistId == artist))
            .GroupBy(file => file.EmbeddingModel)
            .OrderByDescending(group => group.Count())
            .Select(group => group.Key)
            .FirstOrDefaultAsync(cancellationToken);

    /// <summary>One artist's centroid, or null where none of their songs has a vector of this model.</summary>
    internal static async Task<float[]?> CentroidOfArtistAsync(
        FonotecaDbContext db,
        ArtistId artist,
        string model,
        CancellationToken cancellationToken)
    {
        var centroid = new SonicScans.Centroid();

        var vectors = db.MediaFiles.AsNoTracking()
            .Where(file => file.EmbeddingModel == model
                && file.Embedding != null
                && file.ReleaseGroup!.Credits.Any(credit => credit.ArtistId == artist))
            .Select(file => file.Embedding)
            .AsAsyncEnumerable();

        await foreach (var vector in vectors.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            centroid.Add(vector!);
        }

        return centroid.Result();
    }

    /// <summary>The vectors of some files, for the ones that have one.</summary>
    internal static async Task<Dictionary<MediaFileId, float[]>> VectorsOfAsync(
        FonotecaDbContext db,
        IReadOnlyCollection<MediaFileId> files,
        CancellationToken cancellationToken) =>
        (await db.MediaFiles.AsNoTracking()
            .Where(file => files.Contains(file.Id) && file.Embedding != null)
            .Select(file => new { file.Id, file.Embedding })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false))
        .ToDictionary(file => file.Id, file => file.Embedding!);

    /// <summary>
    /// Each artist's centroid: the mean of the vectors of the songs on albums
    /// billed to them. One read, in parts by artist; the cost held is one
    /// 1280-number sum per artist (10 KB).
    /// </summary>
    internal static async Task<Dictionary<ArtistId, float[]>> CentroidsAsync(
        FonotecaDbContext db,
        string model,
        CancellationToken cancellationToken)
    {
        var parts = await ScanAsync(
                db,
                """
                SELECT c."ArtistId", f."Embedding"
                FROM "ArtistCredits" c JOIN "MediaFiles" f ON f."ReleaseGroupId" = c."ReleaseGroupId"
                WHERE f."EmbeddingModel" = @model AND f."Embedding" IS NOT NULL
                  AND get_byte(uuid_send(c."ArtistId"), 15) % @parts = @part
                """,
                model,
                () => new Dictionary<ArtistId, SonicScans.Centroid>(),
                (sums, row) =>
                {
                    var artist = new ArtistId(row.GetGuid(0));
                    if (!sums.TryGetValue(artist, out var centroid)) sums[artist] = centroid = new SonicScans.Centroid();
                    centroid.Add(row.GetFieldValue<float[]>(1));
                },
                cancellationToken)
            .ConfigureAwait(false);

        // An artist is in one part only, so the parts are joined, not summed.
        return parts
            .SelectMany(part => part)
            .Select(pair => (pair.Key, Vector: pair.Value.Result()))
            .Where(pair => pair.Vector is not null)
            .ToDictionary(pair => pair.Key, pair => pair.Vector!);
    }

    /// <summary>
    /// Reads every vector of a model once, in <see cref="ReadPartitions"/>
    /// parts at the same time, each into a scan of its own.
    /// </summary>
    /// <remarks>
    /// Decoding a <c>real[]</c> is what costs, not the scan: a hundred thousand
    /// vectors take 5.5 s on one connection and 2.8 s on four, and the ranking
    /// itself 0.3 s. A part is the last byte of an id, which a UUIDv7 leaves
    /// random: the table is read once per part, but only the vectors of its
    /// own are fetched. A connection of its own each, because a reader
    /// holds one.
    /// </remarks>
    private static async Task<TScan[]> ScanAsync<TScan>(
        FonotecaDbContext db,
        string sql,
        string model,
        Func<TScan> newScan,
        Action<TScan, DbDataReader> read,
        CancellationToken cancellationToken)
    {
        var connectionString = db.Database.GetConnectionString();

        return await Task.WhenAll(Enumerable.Range(0, ReadPartitions).Select(async part =>
        {
            var scan = newScan();

            var connection = new NpgsqlConnection(connectionString);
            await using var connectionLease = connection.ConfigureAwait(false);
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

            var command = new NpgsqlCommand(sql, connection);
            await using var commandLease = command.ConfigureAwait(false);
            command.Parameters.AddWithValue("model", model);
            command.Parameters.AddWithValue("parts", ReadPartitions);
            command.Parameters.AddWithValue("part", part);

            var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            await using var readerLease = reader.ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                read(scan, reader);
            }

            return scan;
        })).ConfigureAwait(false);
    }
}
