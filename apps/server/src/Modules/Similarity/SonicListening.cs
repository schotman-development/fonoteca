using System.Threading.Channels;
using Fonoteca.Similarity.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Fonoteca.Similarity;

/// <summary>
/// Listens to every song with no vector of the current model, one at a time, saving each as it is
/// done so that a stopped run loses one song. A song the model could not hear is saved with no vector, so
/// it is not asked again; a song whose file is not there is left for the next run, and so is one the
/// model crashed on, since a crash says nothing about the file: a run ends after a few in a row, or a
/// broken model would stand for every song. A run that has walked the whole library then drops the
/// vectors of songs the library no longer holds.
/// </summary>
internal sealed partial class SonicListening(
    SimilarityOptions options,
    ISongsToHear songs,
    IEmbedder embedder,
    IDbContextFactory<SimilarityDbContext> database,
    TimeProvider time,
    ILogger<SonicListening> logger) : ISonicListening
{
    private const int PageSize = 200;
    private const int CrashesInARowThatEndARun = 3;
    private const int DropsAtOnce = 1000;

    private int _crashesInARow;

    private readonly Channel<bool> _woken = Channel.CreateBounded<bool>(
        new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });

    public void Wake() => _woken.Writer.TryWrite(true);

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        if (!options.IsListening)
        {
            return;
        }

        while (await _woken.Reader.WaitToReadAsync(cancellationToken).ConfigureAwait(false))
        {
            _woken.Reader.TryRead(out _);
            try
            {
                await ListenToAllAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (EmbedderUnavailableException unavailable)
            {
                LogUnavailable(logger, unavailable.Message);
            }
        }
    }

    internal async Task ListenToAllAsync(CancellationToken cancellationToken)
    {
        _crashesInARow = 0;
        var held = new HashSet<string>(StringComparer.Ordinal);
        string? after = null;
        while (await songs.NextAsync(after, PageSize, cancellationToken).ConfigureAwait(false) is { Count: > 0 } page)
        {
            after = page[^1].SongId;
            held.UnionWith(page.Select(song => song.SongId));
            foreach (var song in await WithoutVectorsAsync(page, cancellationToken).ConfigureAwait(false))
            {
                await ListenAsync(song, cancellationToken).ConfigureAwait(false);
            }
        }

        // A library that shows no songs at all may be an unmounted one: nothing is dropped then.
        if (held.Count > 0)
        {
            await DropVectorsNotInAsync(held, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task DropVectorsNotInAsync(HashSet<string> held, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var gone = (await context.Vectors.AsNoTracking().Select(row => row.SongId).ToListAsync(cancellationToken)
            .ConfigureAwait(false)).Where(id => !held.Contains(id)).ToList();
        foreach (var batch in gone.Chunk(DropsAtOnce))
        {
            await context.Vectors.Where(row => batch.Contains(row.SongId)).ExecuteDeleteAsync(cancellationToken)
                .ConfigureAwait(false);
        }
    }

    private async Task<List<SongToHear>> WithoutVectorsAsync(
        IReadOnlyList<SongToHear> page,
        CancellationToken cancellationToken)
    {
        var ids = page.Select(song => song.SongId).ToArray();
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var heard = await context.Vectors.AsNoTracking()
            .Where(row => ids.Contains(row.SongId) && row.Model == options.Model)
            .Select(row => row.SongId)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return page.Where(song => !heard.Contains(song.SongId)).ToList();
    }

    private async Task ListenAsync(SongToHear song, CancellationToken cancellationToken)
    {
        if (!File.Exists(song.Path))
        {
            return;
        }

        float[]? values;
        try
        {
            values = await embedder.EmbedAsync(song.Path, cancellationToken).ConfigureAwait(false) is { } heard
                ? Vectors.Normalised(heard)
                : null;
        }
        catch (UnreadableAudioException unreadable)
        {
            LogUnreadable(logger, song.SongId, unreadable.Message);
            values = null;
        }
        catch (EmbedderCrashedException crashed)
        {
            LogCrashed(logger, song.SongId, crashed.Message);
            _crashesInARow++;
            if (_crashesInARow >= CrashesInARowThatEndARun)
            {
                throw new EmbedderUnavailableException($"The model failed on {_crashesInARow} songs in a row: {crashed.Message}");
            }

            return;
        }

        _crashesInARow = 0;

        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var row = await context.Vectors.FindAsync([song.SongId], cancellationToken).ConfigureAwait(false);
        if (row is null)
        {
            context.Vectors.Add(new VectorRow
            {
                SongId = song.SongId,
                Model = options.Model,
                Values = values,
                HeardAt = time.GetUtcNow(),
            });
        }
        else
        {
            row.Model = options.Model;
            row.Values = values;
            row.HeardAt = time.GetUtcNow();
        }

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    [LoggerMessage(LogLevel.Error, "Songs are not listened to: {Reason}")]
    private static partial void LogUnavailable(ILogger logger, string reason);

    [LoggerMessage(LogLevel.Warning, "The model failed on song {SongId}, which is asked again next run: {Reason}")]
    private static partial void LogCrashed(ILogger logger, string songId, string reason);

    [LoggerMessage(LogLevel.Warning, "Song {SongId} could not be listened to: {Reason}")]
    private static partial void LogUnreadable(ILogger logger, string songId, string reason);
}
