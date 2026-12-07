using System.Collections.Concurrent;
using System.Threading.Channels;
using Fonoteca.Insights.Sources;
using Fonoteca.Insights.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Fonoteca.Insights;

/// <summary>
/// Answers from the database. What was never asked is asked now, once however many want it; what has
/// grown old is given as it is and queued to be asked again, so nothing but the first ask waits on a
/// service, and nothing is asked on a timer.
/// </summary>
internal sealed partial class OutsideFactStore(
    IDbContextFactory<InsightsDbContext> database,
    OutsideSources sources,
    InsightsOptions options,
    TimeProvider clock,
    ILogger<OutsideFactStore> log) : IOutsideFacts, IOutsideFactsRefresh, IDisposable
{
    private readonly Channel<Ask> _asked = Channel.CreateBounded<Ask>(
        new BoundedChannelOptions(256) { FullMode = BoundedChannelFullMode.DropWrite });

    // One ask per id in flight: the same id wanted twice is fetched once, and it runs on its own
    // until the host stops, so one caller giving up does not end it for the rest.
    private readonly ConcurrentDictionary<Ask, Lazy<Task<bool>>> _inFlight = new();
    private readonly CancellationTokenSource _stopping = new();

    // Asks already waiting in the channel, so a busy artist is queued once, not on every request.
    private readonly ConcurrentDictionary<Ask, bool> _queued = new();

    // Asks the services failed to answer, and when: they are not asked again at every request.
    private readonly ConcurrentDictionary<Ask, DateTimeOffset> _failedAt = new();

    public void Dispose() => _stopping.Dispose();

    public async Task<ArtistFacts?> FindArtistAsync(string musicBrainzId, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(musicBrainzId, out var id))
        {
            return null;
        }

        var key = id.ToString();
        var row = await ReadAsync(context => context.Artists.AsNoTracking().SingleOrDefaultAsync(row => row.ArtistId == key, cancellationToken), cancellationToken)
            .ConfigureAwait(false);
        if (row is null)
        {
            await AskAsync(new Ask(Kind.Artist, key), cancellationToken).ConfigureAwait(false);
            row = await ReadAsync(context => context.Artists.AsNoTracking().SingleOrDefaultAsync(row => row.ArtistId == key, cancellationToken), cancellationToken)
                .ConfigureAwait(false);
        }
        else if (IsOld(row.AskedAt))
        {
            Queue(new Ask(Kind.Artist, key));
        }

        return row is null ? null : new ArtistFacts(row.Biography, row.Url);
    }

    public async Task<AlbumFacts?> FindAlbumAsync(string releaseMusicBrainzId, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(releaseMusicBrainzId, out var id))
        {
            return null;
        }

        var key = id.ToString();
        var row = await ReadAsync(context => context.Albums.AsNoTracking().SingleOrDefaultAsync(row => row.AlbumId == key, cancellationToken), cancellationToken)
            .ConfigureAwait(false);
        if (row is null)
        {
            await AskAsync(new Ask(Kind.Album, key), cancellationToken).ConfigureAwait(false);
            row = await ReadAsync(context => context.Albums.AsNoTracking().SingleOrDefaultAsync(row => row.AlbumId == key, cancellationToken), cancellationToken)
                .ConfigureAwait(false);
        }
        else if (IsOld(row.AskedAt))
        {
            Queue(new Ask(Kind.Album, key));
        }

        return row is null ? null : new AlbumFacts(row.Notes, row.Url);
    }

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        using var stopping = cancellationToken.Register(_stopping.Cancel);
        try
        {
            await foreach (var ask in _asked.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
            {
                await AskAsync(ask, cancellationToken).ConfigureAwait(false);
                _queued.TryRemove(ask, out _);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Stopping.
        }
    }

    private bool IsOld(DateTimeOffset askedAt) => clock.GetUtcNow() - askedAt > options.RefreshAfter;

    private async Task<T?> ReadAsync<T>(Func<InsightsDbContext, Task<T?>> read, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        return await read(context).ConfigureAwait(false);
    }

    private void Queue(Ask ask)
    {
        if (_queued.TryAdd(ask, true) && !_asked.Writer.TryWrite(ask))
        {
            _queued.TryRemove(ask, out _);
        }
    }

    private async Task AskAsync(Ask ask, CancellationToken cancellationToken)
    {
        if (_failedAt.TryGetValue(ask, out var failedAt) && clock.GetUtcNow() - failedAt < options.RetryFailedAfter)
        {
            return;
        }

        var inFlight = _inFlight.GetOrAdd(ask, wanted => new Lazy<Task<bool>>(() => FetchAndForgetAsync(wanted))).Value;
        await inFlight.WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task<bool> FetchAndForgetAsync(Ask ask)
    {
        try
        {
            var kept = await FetchAndKeepAsync(ask, _stopping.Token).ConfigureAwait(false);
            if (kept)
            {
                _failedAt.TryRemove(ask, out _);
            }
            else
            {
                _failedAt[ask] = clock.GetUtcNow();
            }

            return kept;
        }
        finally
        {
            _inFlight.TryRemove(ask, out _);
        }
    }

    // What could not be asked is kept as nothing at all: asking again is what would answer it.
    private async Task<bool> FetchAndKeepAsync(Ask ask, CancellationToken cancellationToken)
    {
        try
        {
            using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
            var now = clock.GetUtcNow();
            if (ask.Kind == Kind.Artist)
            {
                var (biography, url) = await sources.AskAboutArtistAsync(Guid.Parse(ask.Id), cancellationToken)
                    .ConfigureAwait(false);
                var row = await context.Artists.SingleOrDefaultAsync(row => row.ArtistId == ask.Id, cancellationToken)
                    .ConfigureAwait(false);
                if (row is null)
                {
                    context.Artists.Add(new ArtistFactsRow
                    {
                        ArtistId = ask.Id,
                        Biography = biography,
                        Url = url,
                        AskedAt = now,
                    });
                }
                else
                {
                    (row.Biography, row.Url, row.AskedAt) = (biography, url, now);
                }
            }
            else
            {
                var (notes, url) = await sources.AskAboutAlbumAsync(Guid.Parse(ask.Id), cancellationToken)
                    .ConfigureAwait(false);
                var row = await context.Albums.SingleOrDefaultAsync(row => row.AlbumId == ask.Id, cancellationToken)
                    .ConfigureAwait(false);
                if (row is null)
                {
                    context.Albums.Add(new AlbumFactsRow { AlbumId = ask.Id, Notes = notes, Url = url, AskedAt = now });
                }
                else
                {
                    (row.Notes, row.Url, row.AskedAt) = (notes, url, now);
                }
            }

            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            // Somebody else's service or somebody else's text: whatever it was, one ask is not worth the host.
            NotAsked(log, ask.Kind, exception.GetType().Name);
            return false;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not ask about an {Kind} ({Reason}); it is asked again next time.")]
    private static partial void NotAsked(ILogger log, Kind kind, string reason);

    private enum Kind
    {
        Artist,
        Album,
    }

    private readonly record struct Ask(Kind Kind, string Id);
}
