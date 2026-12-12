using Fonoteca.Kernel.Events;
using Fonoteca.Kernel.Jobs;
using Fonoteca.Library.Index;
using Fonoteca.Library.Quality;
using Fonoteca.Sdk.MusicBrainz;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Fonoteca.Library.Enrichment;

/// <summary>
/// Asks MusicBrainz about every artist and album the files name by id, stage by stage: artists, then releases.
/// <see cref="IMusicBrainz"/> keeps what it is told, so the answers are the catalogue and this pass has no rows
/// of its own: an artist it holds is skipped, a release is asked for again at the cost of a read of what is kept.
/// MusicBrainz not answering ends the pass, since nothing was asked and the next run asks the same.
/// </summary>
internal sealed partial class LibraryEnrichment(
    IDbContextFactory<LibraryDbContext> database,
    IMusicBrainz musicBrainz,
    IEventLog log,
    ILogger<LibraryEnrichment> logger) : IJobSource, IPassRunner, IDisposable
{
    private const string PassName = "Enrich";

    private readonly PassRun _run = new(PassName);

    string IPassRunner.Pass => PassName;

    Task IPassRunner.RunAsync(CancellationToken cancellationToken) =>
        _run.Begin(RunAndReportAsync).WaitAsync(cancellationToken);

    public Task<IReadOnlyList<JobProgress>> GetProgressAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<JobProgress>>([_run.Progress()]);

    public Task<bool> CancelAsync(string pass, CancellationToken cancellationToken) =>
        Task.FromResult(_run.Cancel(pass));

    public void Dispose() => _run.Dispose();

    private async Task RunAndReportAsync(CancellationToken cancellationToken)
    {
        try
        {
            await EnrichAsync(cancellationToken).ConfigureAwait(false);
            _run.Finish();
            await TellAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (MusicBrainzUnavailableException exception)
        {
            LogUnavailable(logger, exception);
        }
        catch (OperationCanceledException)
        {
            LogStopped(logger);
        }
#pragma warning disable CA1031 // Nobody waits for the pass, so this is where its failure surfaces.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            LogFailed(logger, exception);
        }
    }

    private Task TellAsync(CancellationToken cancellationToken)
    {
        var (asked, unknown) = _run.Counts();

        // A run with nothing to ask says nothing: it would add a line for every flow.
        return asked == 0
            ? Task.CompletedTask
            : log.AppendAsync(
                new NewEvent(
                    "Library.Enrich",
                    EnrichmentSummary.Sentence(asked, unknown),
                    new Dictionary<string, long> { ["asked"] = asked, ["unknown"] = unknown }),
                cancellationToken);
    }

    private async Task EnrichAsync(CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var artists = Ids(await context.Artists.AsNoTracking().Where(row => row.MusicBrainzId != null)
            .Select(row => row.MusicBrainzId!).ToListAsync(cancellationToken).ConfigureAwait(false));
        var releases = Ids(await context.Albums.AsNoTracking().Where(row => row.MusicBrainzId != null)
            .Select(row => row.MusicBrainzId!).ToListAsync(cancellationToken).ConfigureAwait(false));
        _run.SetTotal(artists.Count + releases.Count);

        foreach (var id in artists)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (await musicBrainz.FindKeptArtistAsync(id, cancellationToken).ConfigureAwait(false) is not null)
            {
                _run.CountDone();
                continue;
            }

            Count(await musicBrainz.FindArtistAsync(id, cancellationToken).ConfigureAwait(false) is not null);
        }

        foreach (var id in releases)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Count(await musicBrainz.FindReleaseAsync(id, cancellationToken).ConfigureAwait(false) is not null);
        }
    }

    private void Count(bool isKnown)
    {
        _run.CountDone();
        if (!isKnown)
        {
            _run.CountFlagged();
        }
    }

    /// <summary>A tag can state anything; only what is an id is asked about, each once.</summary>
    private static List<Guid> Ids(IEnumerable<string> stated) =>
        [.. stated.Select(text => Guid.TryParse(text, out var id) ? id : (Guid?)null).OfType<Guid>().Distinct()];

    [LoggerMessage(LogLevel.Warning, "The enrich pass ended: MusicBrainz could not be asked, so nothing more was marked.")]
    private static partial void LogUnavailable(ILogger logger, Exception exception);

    [LoggerMessage(LogLevel.Information, "The enrich pass was stopped.")]
    private static partial void LogStopped(ILogger logger);

    [LoggerMessage(LogLevel.Error, "The enrich pass failed.")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
