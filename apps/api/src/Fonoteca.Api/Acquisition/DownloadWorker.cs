using System.Text.Json;
using Fonoteca.Api.Configuration;
using Fonoteca.Api.Endpoints;
using Fonoteca.Api.Library;
using Fonoteca.Api.Logging;
using Fonoteca.Api.Realtime;
using Fonoteca.Data;
using Fonoteca.Domain.Abstractions;
using Fonoteca.Domain.Acquisition;
using Fonoteca.Download.Contract;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Fonoteca.Api.Acquisition;

/// <summary>
/// Carries every accepted download from the provider's preparation to the
/// library (ADR 0023).
/// </summary>
/// <remarks>
/// <b>The rows are the worklist, so a restart on either side resumes.</b> A
/// job is Queued (the provider has not been asked), Preparing (it has, and is
/// working), Importing (its tracks are ready and are being copied in) and then
/// Done, Failed or Cancelled. Nothing is held in memory that a row does not
/// say.
///
/// <b>It polls only while there is something to poll.</b> No active row, no
/// timer: it sleeps until a request wakes it. While a provider prepares it asks
/// every <c>Fonoteca:Acquisition:PollSeconds</c>; while a job waits for the
/// library it sleeps until <see cref="LibraryWorkGate.Released"/>.
///
/// <b>Importing waits for the gate rather than being refused.</b> Nobody is at
/// the button any more, so the 409 a download used to answer a busy library
/// with has nobody to read it. One job imports at a time, which is what two
/// runs writing one folder need.
/// </remarks>
public sealed class DownloadWorker(
    IServiceScopeFactory scopes,
    DownloadProviders providers,
    LibraryWorkGate gate,
    IHubContext<JobsHub, IJobsClient> hub,
    IClock clock,
    IOptions<FonotecaOptions> options,
    ILogger<DownloadWorker> logger) : BackgroundService
{
    public const string JobKind = "acquire.download";

    private static readonly DownloadJobState[] ActiveStates =
        [DownloadJobState.Queued, DownloadJobState.Preparing, DownloadJobState.Importing];

    private readonly SemaphoreSlim _wake = new(0, 1);

    /// <summary>Asks the worker to look at the rows now.</summary>
    public void Wake()
    {
        try
        {
            _wake.Release();
        }
        catch (SemaphoreFullException)
        {
            // Already woken; the pending wake covers this one too.
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        gate.Released += Wake;

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                var anyActive = await RoundAsync(stoppingToken).ConfigureAwait(false);

                // Idle: wait for a request. Active: look again after a poll
                // interval, or sooner when asked.
                var wait = anyActive
                    ? TimeSpan.FromSeconds(Math.Max(1, options.Value.Acquisition.PollSeconds))
                    : Timeout.InfiniteTimeSpan;

                await _wake.WaitAsync(wait, stoppingToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Shutdown.
        }
        finally
        {
            gate.Released -= Wake;
        }
    }

    /// <summary>One look at every active row. True while any is left to look at again.</summary>
    internal async Task<bool> RoundAsync(CancellationToken cancellationToken)
    {
        // The first round also covers rows left active by a previous run.
        List<Guid> ids;

        var scope = scopes.CreateAsyncScope();

        await using (scope.ConfigureAwait(false))
        {
            var db = scope.ServiceProvider.GetRequiredService<FonotecaDbContext>();

            ids = await db.DownloadJobs
                .Where(job => ActiveStates.Contains(job.State))
                .OrderBy(job => job.CreatedUtc)
                .Select(job => job.Id)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
        }

        var remaining = false;

        foreach (var id in ids)
        {
            try
            {
                remaining |= await StepAsync(id, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception cause)
            {
                // No single download may end the worker: a hosted service that
                // throws stops the host. The job is failed with the reason, so
                // it does not come round again forever.
                Log.DownloadJobCrashed(logger, id, cause);
                await FailAsync(id, cause.Message, cancellationToken).ConfigureAwait(false);
            }
        }

        return remaining;
    }

    /// <summary>Moves one job one step. True while it is still active afterwards.</summary>
    private async Task<bool> StepAsync(Guid id, CancellationToken cancellationToken)
    {
        var scope = scopes.CreateAsyncScope();

        await using (scope.ConfigureAwait(false))
        {
            var db = scope.ServiceProvider.GetRequiredService<FonotecaDbContext>();
            var job = await db.DownloadJobs.FindAsync([id], cancellationToken).ConfigureAwait(false);

            if (job is null || !ActiveStates.Contains(job.State)) return false;

            var provider = providers.Find(job.Provider);

            if (provider is null)
            {
                await SaveAsync(db, job, DownloadJobState.Failed, $"No download provider '{job.Provider}' is configured any more.", cancellationToken)
                    .ConfigureAwait(false);
                return false;
            }

            try
            {
                switch (job.State)
                {
                    case DownloadJobState.Queued:
                        job.ProviderDownloadId = await provider
                            .StartAsync(job.AlbumId, job.TrackId is { } track ? [track] : null, cancellationToken)
                            .ConfigureAwait(false);
                        await SaveAsync(db, job, DownloadJobState.Preparing, null, cancellationToken).ConfigureAwait(false);
                        return true;

                    case DownloadJobState.Preparing:
                        return await PrepareAsync(db, job, provider, cancellationToken).ConfigureAwait(false);

                    default:
                        return await ImportAsync(scope.ServiceProvider, db, job, provider, cancellationToken).ConfigureAwait(false);
                }
            }
            catch (ProviderUnavailableException cause) when (job.State == DownloadJobState.Preparing)
            {
                // Transient, and only a question: the row stays, saying why,
                // and is asked again — until it has gone unanswered for as long
                // as a silent preparation is allowed. Not a Queued one: that
                // asked the provider to start, and a POST is never repeated.
                if (Stalled(job))
                {
                    await SaveAsync(db, job, DownloadJobState.Failed, cause.Message, cancellationToken).ConfigureAwait(false);
                    return false;
                }

                job.Message = cause.Message;
                await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                return true;
            }
            catch (ProviderException cause)
            {
                await SaveAsync(db, job, DownloadJobState.Failed, cause.Message, cancellationToken).ConfigureAwait(false);
                return false;
            }
            catch (Exception cause) when (cause is IOException or UnauthorizedAccessException)
            {
                // The disk, not the provider: a full volume and an unwritable
                // folder are both ordinary.
                await SaveAsync(db, job, DownloadJobState.Failed, $"The download could not be written to disk: {cause.Message}", cancellationToken)
                    .ConfigureAwait(false);
                return false;
            }
        }
    }

    private async Task<bool> PrepareAsync(
        FonotecaDbContext db,
        DownloadJob job,
        DownloadProviderClient provider,
        CancellationToken cancellationToken)
    {
        var status = await provider.StatusAsync(job.ProviderDownloadId!, cancellationToken).ConfigureAwait(false);

        if (status is null)
        {
            // A provider that lost the download (it restarted, or forgot it).
            // Asking again resumes by name, so nothing fetched is wasted.
            await SaveAsync(db, job, DownloadJobState.Failed, $"{provider.Name} no longer has this download. Ask for the album again.", cancellationToken)
                .ConfigureAwait(false);
            return false;
        }

        switch (status.State)
        {
            case DownloadStates.Failed:
                await SaveAsync(db, job, DownloadJobState.Failed, status.Message ?? $"{provider.Name} could not prepare the download.", cancellationToken)
                    .ConfigureAwait(false);
                return false;

            case DownloadStates.Ready:
                job.Progress = status.Progress;
                await SaveAsync(db, job, DownloadJobState.Importing, null, cancellationToken).ConfigureAwait(false);
                return true;

            case DownloadStates.Preparing:
                return await KeepPreparingAsync(db, job, status, cancellationToken).ConfigureAwait(false);

            default:
                await SaveAsync(db, job, DownloadJobState.Failed, $"{provider.Name} reported a state this server does not know ('{DownloadProviderClient.Clean(status.State, 40)}').", cancellationToken)
                    .ConfigureAwait(false);
                return false;
        }
    }

    /// <summary>
    /// Records a provider still preparing. The row's <c>UpdatedUtc</c> moves
    /// only when something did, so how long it has not is the time since.
    /// </summary>
    private async Task<bool> KeepPreparingAsync(
        FonotecaDbContext db,
        DownloadJob job,
        DownloadStatusBody status,
        CancellationToken cancellationToken)
    {
        if (status.Progress == job.Progress && status.Message == job.Message)
        {
            if (!Stalled(job)) return true;

            await SaveAsync(db, job, DownloadJobState.Failed, "The provider has made no progress preparing this download for too long.", cancellationToken)
                .ConfigureAwait(false);
            return false;
        }

        job.Progress = status.Progress;
        await SaveAsync(db, job, DownloadJobState.Preparing, status.Message, cancellationToken).ConfigureAwait(false);
        return true;
    }

    private bool Stalled(DownloadJob job) =>
        clock.UtcNow - job.UpdatedUtc > TimeSpan.FromMinutes(options.Value.Acquisition.PrepareTimeoutMinutes);

    private async Task<bool> ImportAsync(
        IServiceProvider services,
        FonotecaDbContext db,
        DownloadJob job,
        DownloadProviderClient provider,
        CancellationToken cancellationToken)
    {
        if (!gate.TryEnter(Acquiring.Kind, out var lease))
        {
            job.Message = "Waiting for the library to be free.";
            await SaveAsync(db, job, DownloadJobState.Importing, job.Message, cancellationToken).ConfigureAwait(false);
            return true;
        }

        AlbumUpgrade result;
        bool scanned;

        using (lease)
        {
            (result, scanned) = await services.GetRequiredService<AlbumImport>()
                .RunAsync(job, provider, cancellationToken)
                .ConfigureAwait(false);
        }

        job.ResultJson = JsonSerializer.Serialize(result, JsonSerializerOptions.Web);
        job.Progress = 1;

        // Every track failing is not a download that happened; the result stays
        // on the row so the person can read why each one did.
        var nothingArrived = result.Download is { Tracks: { Count: > 0 } tracks } && tracks.All(track => track.Outcome == TrackOutcome.Failed);

        await SaveAsync(
                db, job,
                nothingArrived ? DownloadJobState.Failed : DownloadJobState.Done,
                nothingArrived ? "Nothing was downloaded: every track failed." : null,
                cancellationToken)
            .ConfigureAwait(false);

        await provider.ForgetAsync(job.ProviderDownloadId!, CancellationToken.None).ConfigureAwait(false);

        // After the lease: starting identification takes the gate itself.
        if (scanned && options.Value.IdentifyAfterScan)
        {
            services.GetRequiredService<IdentificationService>().Start();
        }

        return false;
    }

    private async Task FailAsync(Guid id, string message, CancellationToken cancellationToken)
    {
        var scope = scopes.CreateAsyncScope();

        await using (scope.ConfigureAwait(false))
        {
            var db = scope.ServiceProvider.GetRequiredService<FonotecaDbContext>();

            if (await db.DownloadJobs.FindAsync([id], cancellationToken).ConfigureAwait(false) is { } job)
            {
                await SaveAsync(db, job, DownloadJobState.Failed, message, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private async Task SaveAsync(
        FonotecaDbContext db,
        DownloadJob job,
        DownloadJobState state,
        string? message,
        CancellationToken cancellationToken)
    {
        // A person's cancel lands while this step is out talking to the
        // provider, and the row loaded before it still says active. Whatever
        // the step learned is dropped, and a provider download it just started
        // is forgotten — the cancel could not know its id.
        var stored = await db.DownloadJobs
            .AsNoTracking()
            .Where(row => row.Id == job.Id)
            .Select(row => row.State)
            .SingleAsync(cancellationToken)
            .ConfigureAwait(false);

        if (stored == DownloadJobState.Cancelled)
        {
            db.Entry(job).State = EntityState.Detached;

            if (job.ProviderDownloadId is { } started && providers.Find(job.Provider) is { } provider)
            {
                await provider.ForgetAsync(started, CancellationToken.None).ConfigureAwait(false);
            }

            return;
        }

        job.State = state;
        job.Message = message;
        job.UpdatedUtc = clock.UtcNow;

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        await hub.Clients.All
            .JobProgress(new JobProgressMessage(
                job.Id.ToString(), JobKind, state.ToString(), (int)Math.Round(job.Progress * 100), 100, job.Title, clock.UtcNow))
            .ConfigureAwait(false);
    }
}
