using System.Globalization;
using Fonoteca.Kernel.Events;
using Fonoteca.Kernel.Jobs;
using Fonoteca.Library.Index;
using Fonoteca.Library.Quality;
using Fonoteca.Library.Scan;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Fonoteca.Library.Identify.Recognition;

/// <summary>
/// Fingerprints each file no tag has named and asks AcoustID what it is, keeping the answer in
/// <c>Identification</c> beside the size and time it was asked at. The answer "no such recording" is kept
/// too, or a library full of music AcoustID has never heard would be asked about forever. Nothing is
/// written to a file: that is the tag write's job. Lookups are serial, one per <see cref="LibraryOptions.AcoustIdInterval"/>.
/// </summary>
internal sealed partial class LibraryIdentification(
    LibraryOptions options,
    IDbContextFactory<LibraryDbContext> database,
    IEventLog log,
    ILogger<LibraryIdentification> logger) : IJobSource, IPassRunner, IDisposable
{
    private const string PassName = "Identify";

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
            if (string.IsNullOrWhiteSpace(options.AcoustIdApiKey))
            {
                LogNoKey(logger);
                return;
            }

            await AskAboutPendingAsync(cancellationToken).ConfigureAwait(false);
            _run.Finish();
            await TellAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (ProgramMissingException exception)
        {
            LogProgramMissing(logger, exception);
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
        var (asked, notIdentified) = _run.Counts();

        // A run with nothing pending says nothing: it would add a line for every flow.
        return asked == 0
            ? Task.CompletedTask
            : log.AppendAsync(
                new NewEvent(
                    "Library.Identify",
                    $"Asked about {Count(asked)} files: {Count(asked - notIdentified)} identified, {Count(notIdentified)} not",
                    new Dictionary<string, long> { ["files"] = asked, ["notIdentified"] = notIdentified }),
                cancellationToken);
    }

    private static string Count(long value) => value.ToString("N0", CultureInfo.InvariantCulture);

    private async Task AskAboutPendingAsync(CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var songs = await context.Songs.AsNoTracking()
            .Select(song => new HeldFile(song.Key, song.RootId, song.Path, song.Size, song.Modified, song.RecordingId != null))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var before = await context.Identification.AsNoTracking().ToDictionaryAsync(row => row.SongKey, cancellationToken).ConfigureAwait(false);

        // A file whose tags already name its recording has been answered by the better source.
        var pending = songs.Where(song => !song.IsNamed && IsStale(before.GetValueOrDefault(song.Key), song)).ToList();
        _run.SetTotal(pending.Count);

        using var http = new HttpClient { BaseAddress = new Uri(options.AcoustIdUrl) };
        var client = new AcoustIdClient(http, options.AcoustIdApiKey!);
        foreach (var file in pending)
        {
            await AskAboutAsync(context, client, file, cancellationToken).ConfigureAwait(false);
        }

        // Rows of songs the index no longer holds; never from an index that holds none, which may be an unmounted volume's.
        if (songs.Count > 0)
        {
            var held = songs.Select(song => song.Key).ToHashSet();
            foreach (var gone in before.Keys.Where(key => !held.Contains(key)).Chunk(1000))
            {
                await context.Identification.Where(row => gone.Contains(row.SongKey)).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
            }
        }
    }

    /// <summary>An answer is about the file as it was then; a file that has since changed is asked again.</summary>
    private static bool IsStale(IdentificationRow? asked, HeldFile song) =>
        asked is null || asked.Size != song.Size || asked.Modified != song.Modified;

    private async Task AskAboutAsync(LibraryDbContext context, AcoustIdClient client, HeldFile file, CancellationToken cancellationToken)
    {
        var root = options.Roots.FirstOrDefault(each => each.Id == file.RootId);
        var path = root is null ? null : Path.Combine(root.Path, file.Path);
        if (path is null || !File.Exists(path))
        {
            return;
        }

        var fingerprint = await Fpcalc.RunAsync(options.FpcalcPath, path, cancellationToken).ConfigureAwait(false);
        AcoustIdChoice choice;
        if (fingerprint is null)
        {
            choice = new AcoustIdChoice(IdentificationOutcome.Unfingerprintable, null, null);
        }
        else
        {
            // A failed lookup throws and ends the pass: the file stays pending, not marked as unknown.
            choice = AcoustIdSelection.Choose(await client.LookupAsync(fingerprint, cancellationToken).ConfigureAwait(false));
            await Task.Delay(options.AcoustIdInterval, cancellationToken).ConfigureAwait(false);
        }

        await context.Identification.Where(row => row.SongKey == file.Key).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        context.Identification.Add(new IdentificationRow
        {
            SongKey = file.Key,
            Size = file.Size,
            Modified = file.Modified,
            Outcome = choice.Outcome,
            RecordingId = choice.RecordingId,
            Score = choice.Score,
            CheckedUtc = DateTimeOffset.UtcNow,
        });
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        context.ChangeTracker.Clear();

        _run.CountDone();
        if (choice.Outcome != IdentificationOutcome.Identified)
        {
            _run.CountFlagged();
        }
    }

    private sealed record HeldFile(string Key, int RootId, string Path, long Size, DateTimeOffset Modified, bool IsNamed);

    [LoggerMessage(LogLevel.Warning, "The identify pass did not run: Fonoteca:AcoustIdApiKey is not set, so no file was asked about or marked.")]
    private static partial void LogNoKey(ILogger logger);

    [LoggerMessage(LogLevel.Error, "The identify pass ended: fpcalc did not start, so no file was fingerprinted or marked.")]
    private static partial void LogProgramMissing(ILogger logger, Exception exception);

    [LoggerMessage(LogLevel.Information, "The identify pass was stopped.")]
    private static partial void LogStopped(ILogger logger);

    [LoggerMessage(LogLevel.Error, "The identify pass failed; the file being asked about stays pending.")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
