using System.Text.Json;
using Fonoteca.Data;
using Fonoteca.Api.Endpoints;
using Fonoteca.Domain.Abstractions;
using Fonoteca.Domain.Acquisition;
using Microsoft.EntityFrameworkCore;

namespace Fonoteca.Api.Acquisition;

/// <summary>Who asked for which album, and how.</summary>
/// <param name="Held">The folder a row named for replacing, or null to let the catalogue find one.</param>
/// <param name="Confirmed">A person has said to replace the held folder though its files cannot be shown to be this album.</param>
/// <param name="Separate">A person has said this is not the album held.</param>
/// <param name="TrackId">Set for a single-track download.</param>
public sealed record AcquireRequest(
    string ProviderId,
    string AlbumId,
    string ActorId,
    HeldFolder? Held = null,
    bool Confirmed = false,
    bool Separate = false,
    string? TrackId = null);

/// <summary>
/// What a request came to: a download queued, an offer refused before anything
/// was fetched, or a problem a person has to act on.
/// </summary>
public sealed record AcquireOutcome(DownloadJob? Job, AlbumUpgrade? Refused, AcquireProblem? Problem)
{
    internal static AcquireOutcome Queued(DownloadJob job) => new(job, null, null);

    internal static AcquireOutcome Declined(AlbumUpgrade refusal) => new(null, refusal, null);

    internal static AcquireOutcome Failed(string title, string detail, int status) =>
        new(null, null, new AcquireProblem(title, detail, status));
}

public sealed record AcquireProblem(string Title, string Detail, int Status);

/// <summary>
/// Everything a download decides before a byte is fetched (ADR 0023).
/// </summary>
/// <remarks>
/// <b>Answered in the request, because the answer is a question for a
/// person.</b> Whether this album is the one already held, whether the offer is
/// better, whether file replacement is allowed: each of these is something the
/// person at the button can change their mind about, and none of them is
/// something to find out an hour later in a list of failed downloads. Only a
/// request that passes becomes a row, and the rest of its life is the
/// <see cref="DownloadWorker"/>'s.
///
/// <b>A second press is the first press.</b> Asking again for an album that is
/// already queued or running returns that row, so a double-click and a second
/// tab cannot start two fetches of one folder.
/// </remarks>
public sealed class AcquisitionService(
    DownloadProviders providers,
    AlbumReplacementService replacements,
    AlbumFetch fetch,
    FonotecaDbContext db,
    DownloadWorker worker,
    IClock clock)
{
    private static readonly SemaphoreSlim EnqueueLock = new(1, 1);

    private static readonly DownloadJobState[] ActiveStates =
        [DownloadJobState.Queued, DownloadJobState.Preparing, DownloadJobState.Importing];

    public async Task<AcquireOutcome> RequestAsync(AcquireRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var provider = providers.Require(request.ProviderId);

        // Before anything is asked: the same id rule the client holds a provider to.
        foreach (var id in new[] { request.AlbumId, request.TrackId }.OfType<string>())
        {
            if (!DownloadProviderClient.IsUsableId(id))
            {
                throw new ProviderRejectedException(provider.Name, $"'{DownloadProviderClient.Clean(id, 40)}' is not an id {provider.Name} can be asked about.");
            }
        }

        var album = await provider.GetAlbumAsync(request.AlbumId, cancellationToken).ConfigureAwait(false)
            ?? throw new ProviderRejectedException(provider.Name, $"{provider.Name} has no album {request.AlbumId}.");

        if (request.TrackId is { } trackId)
        {
            return album.Tracks.Any(track => track.Id == trackId && track.Available)
                ? await EnqueueAsync(request, album, DownloadJobKind.Track, held: null, cancellationToken).ConfigureAwait(false)
                : AcquireOutcome.Failed(
                    "No such track",
                    $"{provider.Name} offers no track {trackId} on this album.",
                    StatusCodes.Status404NotFound);
        }

        var held = request.Held;

        if (held is null && !request.Separate)
        {
            // An interrupted download of this album is resumed, never replaced by itself.
            var found = (await replacements.HeldAsync(album, cancellationToken).ConfigureAwait(false))
                .Where(folder => !fetch.IsInterrupted(folder.Folder, album))
                .ToList();

            // Two copies held: which one a download replaces is a person's
            // choice, and the Upgrade and Incomplete lists are where they make it.
            if (found.Count > 1)
            {
                return AcquireOutcome.Failed(
                    "Held more than once",
                    $"This album is already held in {found.Count} folders ("
                    + string.Join(", ", found.Select(folder => folder.Folder))
                    + "). Download it from the Upgrade or Incomplete list, which names the one "
                    + "it replaces. Nothing was downloaded.",
                    StatusCodes.Status409Conflict);
            }

            held = found.SingleOrDefault();
        }

        if (held is not null
            && await replacements.RefuseOfferAsync(held.Folder, held.Files, album, request.Confirmed, cancellationToken)
                .ConfigureAwait(false) is { } refusal)
        {
            // A download kept from an earlier attempt to resume is not wanted
            // by an offer that is no longer an upgrade.
            fetch.Discard(album);
            return AcquireOutcome.Declined(new AlbumUpgrade(null, refusal, null));
        }

        return await EnqueueAsync(request, album, DownloadJobKind.Album, held, cancellationToken).ConfigureAwait(false);
    }

    private async Task<AcquireOutcome> EnqueueAsync(
        AcquireRequest request,
        OfferedAlbum album,
        DownloadJobKind kind,
        HeldFolder? held,
        CancellationToken cancellationToken)
    {
        // One check-and-insert at a time, or ten presses at once make ten rows.
        // ponytail: one lock for every album, which is a few milliseconds of a
        // person's click; per-key if a request ever waits on it measurably.
        await EnqueueLock.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            return await EnqueueLockedAsync(request, album, kind, held, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            EnqueueLock.Release();
        }
    }

    private async Task<AcquireOutcome> EnqueueLockedAsync(
        AcquireRequest request,
        OfferedAlbum album,
        DownloadJobKind kind,
        HeldFolder? held,
        CancellationToken cancellationToken)
    {
        var running = await db.DownloadJobs
            .Where(job => job.Provider == request.ProviderId
                && job.AlbumId == request.AlbumId
                && job.Kind == kind
                && job.TrackId == request.TrackId
                && ActiveStates.Contains(job.State))
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        if (running is not null) return AcquireOutcome.Queued(running);

        var now = clock.UtcNow;

        var job = new DownloadJob
        {
            Id = Guid.CreateVersion7(),
            Provider = request.ProviderId,
            AlbumId = request.AlbumId,
            Title = album.Title,
            Artist = album.Artist,
            Kind = kind,
            TrackId = request.TrackId,
            HeldFolder = held?.Folder,
            HeldFiles = held?.Files ?? 0,
            Confirmed = request.Confirmed,
            ActorId = request.ActorId,
            State = DownloadJobState.Queued,
            CreatedUtc = now,
            UpdatedUtc = now,
        };

        db.DownloadJobs.Add(job);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        worker.Wake();

        return AcquireOutcome.Queued(job);
    }

    /// <summary>Stops a download that has not started importing. Importing is not interruptible: files are moving.</summary>
    public async Task<bool?> CancelAsync(Guid id, CancellationToken cancellationToken)
    {
        var job = await db.DownloadJobs.FindAsync([id], cancellationToken).ConfigureAwait(false);

        if (job is null) return null;
        if (job.State == DownloadJobState.Importing) return false;
        if (!ActiveStates.Contains(job.State)) return true;

        job.State = DownloadJobState.Cancelled;
        job.UpdatedUtc = clock.UtcNow;
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        if (job.ProviderDownloadId is { } providerDownload && providers.Find(job.Provider) is { } provider)
        {
            await provider.ForgetAsync(providerDownload, cancellationToken).ConfigureAwait(false);
        }

        return true;
    }

    /// <summary>The job as the wire shows it: its result read back from the row.</summary>
    public static DownloadJobResponse Describe(DownloadJob job) =>
        new(
            job.Id,
            job.Provider,
            job.AlbumId,
            job.Title,
            job.Artist,
            job.Kind.ToString(),
            job.TrackId,
            job.State.ToString(),
            job.Progress,
            job.Message,
            job.ResultJson is null ? null : JsonSerializer.Deserialize<AlbumUpgrade>(job.ResultJson, JsonSerializerOptions.Web),
            job.CreatedUtc,
            job.UpdatedUtc);
}

/// <param name="State">Queued, Preparing, Importing, Done, Failed or Cancelled.</param>
/// <param name="Progress">0 to 1, the provider's own figure while it prepares.</param>
/// <param name="Result">What was fetched and filed, once Done.</param>
public sealed record DownloadJobResponse(
    Guid Id,
    string Provider,
    string AlbumId,
    string Title,
    string? Artist,
    string Kind,
    string? TrackId,
    string State,
    double Progress,
    string? Message,
    AlbumUpgrade? Result,
    DateTimeOffset CreatedUtc,
    DateTimeOffset UpdatedUtc);
