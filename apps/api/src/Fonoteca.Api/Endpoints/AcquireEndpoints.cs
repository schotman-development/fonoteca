using Fonoteca.Api.Acquisition;
using Fonoteca.Data;
using Fonoteca.Domain.Abstractions;
using Fonoteca.Download.Contract;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Fonoteca.Api.Endpoints;

/// <summary>
/// Manual acquisition from the configured download providers: find an album,
/// look at it, ask for it, watch it arrive (ADR 0023).
/// </summary>
/// <remarks>
/// There is no monitoring, no wanted list and no automatic upgrade — every
/// download here is a person who searched, read a track list and pressed a
/// button, which is the same standard the AcoustID submission path holds itself
/// to and for a stronger reason: a provider may spend somebody's subscription.
///
/// A download is <b>accepted</b> here (202 and a job id) and carried out by
/// <see cref="DownloadWorker"/>, so nobody has to keep a tab open. Every
/// question that is a person's to answer — is this the album already held, is
/// the offer better, is replacing allowed — is answered in the request, before
/// anything is fetched.
/// </remarks>
public static class AcquireEndpoints
{
    public static IEndpointRouteBuilder MapAcquireEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/acquire").WithTags("Acquire");

        group.MapGet("/providers", ListProviders)
            .WithName("ListDownloadProviders")
            .WithSummary("The configured download providers and what each says about itself.");

        group.MapGet("/upgrades", UpgradeList.ListUpgrades)
            .WithName("ListUpgrades")
            .WithSummary(
                "Albums worth getting: held in a lossy encoding, held in part, or not held at all.")
            .WithDescription(
                "Three lists, all read out of the catalogue with no request to any provider. `items` is "
                + "quality — an album held in something worse than a shop sells. `incomplete` is "
                + "completeness — an album whose release prints more tracks than the library "
                + "holds, minus the ones whose folder still has unmatched files in it that could "
                + "account for the gap. `missing` is the one that starts from a person rather "
                + "than a file — records MusicBrainz credits to a followed artist that nothing "
                + "here sits under, cut by `Discography.IsGap`. It needs the enrichment pass to "
                + "have browsed those artists; `unbrowsedArtists` says how many it has not.");

        group.MapGet("/downloads", ListDownloads)
            .WithName("ListDownloads")
            .WithSummary("Downloads asked for, newest first: the active ones and the last day's finished ones.");

        group.MapGet("/downloads/{id:guid}", GetDownload)
            .WithName("GetDownload")
            .WithSummary("One download's state and, once done, what it fetched and filed.");

        group.MapDelete("/downloads/{id:guid}", CancelDownload)
            .RequireRole(AccountRoles.Admin)
            .WithName("CancelDownload")
            .WithSummary("Stop a download that has not started importing.");

        group.MapGet("/{provider}/albums", SearchAlbums)
            .WithName("SearchOfferedAlbums")
            .WithSummary("Search a provider for albums.");

        group.MapGet("/{provider}/albums/{albumId}", GetAlbum)
            .WithName("GetOfferedAlbum")
            .WithSummary("One album with its track list.");

        group.MapPost("/{provider}/albums/{albumId}/download", DownloadAlbum)
            .RequireRole(AccountRoles.Admin)
            .WithName("DownloadOfferedAlbum")
            .WithSummary("Ask for an album, replacing the copy already held when it is an upgrade.")
            .WithDescription(
                "Finds the album folder already holding this album, if any, and then does what "
                + "`upgrade` does with it. With none, the album lands under Artist/Album. Answers "
                + "202 with the download once it is accepted, or 200 with the refusal where the "
                + "offer was not an upgrade. Asking again for an album already being fetched "
                + "answers that download.")
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPost("/{provider}/albums/{albumId}/upgrade", UpgradeAlbum)
            .RequireRole(AccountRoles.Admin)
            .WithName("UpgradeOfferedAlbum")
            .WithSummary("Ask for an album and retire the one in the library it replaces.")
            .WithDescription(
                "What the provider offers is compared with the album in the folder first, and nothing is "
                + "fetched unless it is better, or as good with tracks the album is missing. The "
                + "download is then fetched into a hidden folder and measured before anything is "
                + "decided: the old files are moved to Fonoteca:ReplacedPath keeping their layout "
                + "and the new ones take their place, or the download is removed. Replacing needs "
                + "Fonoteca:AllowFileReplacement.")
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPost("/{provider}/albums/{albumId}/tracks/{trackId}/download", DownloadTrack)
            .RequireRole(AccountRoles.Admin)
            .WithName("DownloadOfferedTrack")
            .WithSummary("Ask for one track of an album, into its Artist/Album folder.")
            .WithDescription(
                "Nothing is filed or tagged: the track lands under the name a whole-album "
                + "download would give it, so downloading the album again afterwards finds it "
                + "and files the lot.");

        return app;
    }

    internal static async Task<Ok<IReadOnlyList<ProviderInfo>>> ListProviders(
        DownloadProviders providers,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await providers.InfoAsync(cancellationToken).ConfigureAwait(false));

    internal static async Task<Results<Ok<IReadOnlyList<AlbumSummaryBody>>, ProblemHttpResult>> SearchAlbums(
        string provider,
        [FromQuery] string query,
        DownloadProviders providers,
        CancellationToken cancellationToken,
        [FromQuery] int limit = 25)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return TypedResults.Problem(
                "Give something to search for.", statusCode: StatusCodes.Status400BadRequest);
        }

        try
        {
            return TypedResults.Ok(await providers.Require(provider)
                .SearchAsync(query, Math.Clamp(limit, 1, 100), cancellationToken)
                .ConfigureAwait(false));
        }
        catch (ProviderException cause)
        {
            return Refused(cause);
        }
    }

    internal static async Task<Results<Ok<AlbumBody>, NotFound, ProblemHttpResult>> GetAlbum(
        string provider,
        string albumId,
        DownloadProviders providers,
        CancellationToken cancellationToken)
    {
        try
        {
            return await providers.Require(provider).GetAlbumBodyAsync(albumId, cancellationToken).ConfigureAwait(false)
                is { } album
                ? TypedResults.Ok(album)
                : TypedResults.NotFound();
        }
        catch (ProviderException cause)
        {
            return Refused(cause);
        }
    }

    /// <param name="confirmed">A person has said to replace the held folder though its files cannot be shown to be this album.</param>
    /// <param name="separate">A person has said this is not the album held, to be downloaded as one of its own.</param>
    internal static Task<Results<Accepted<DownloadJobResponse>, Ok<AlbumUpgrade>, ProblemHttpResult>> DownloadAlbum(
        string provider,
        string albumId,
        bool? confirmed,
        bool? separate,
        AcquisitionService acquisition,
        ICallerContext caller,
        CancellationToken cancellationToken) =>
        AcquireAsync(
            new AcquireRequest(provider, albumId, caller.ActorId, null, confirmed == true, separate == true),
            acquisition,
            cancellationToken);

    /// <summary>
    /// <see cref="DownloadAlbum"/>, replacing the folder a row named rather than
    /// the one the catalogue finds.
    /// </summary>
    /// <remarks>
    /// <b>The folder comes from the caller and is never trusted as a path.</b>
    /// It is matched against <c>MediaFiles.Path</c> as a prefix and used to build
    /// an archive path; a caller sending <c>../</c> or an absolute path must not
    /// reach the filesystem. <c>AlbumReplacementService</c> re-derives everything
    /// from the library root, and a folder the catalogue has no files under is
    /// refused before anything is fetched.
    /// </remarks>
    internal static Task<Results<Accepted<DownloadJobResponse>, Ok<AlbumUpgrade>, ProblemHttpResult>> UpgradeAlbum(
        string provider,
        string albumId,
        UpgradeRequest request,
        AcquisitionService acquisition,
        ICallerContext caller,
        CancellationToken cancellationToken)
    {
        if (request is null || string.IsNullOrWhiteSpace(request.Folder))
        {
            return Bad("Name the album folder this download replaces.");
        }

        // `required` in the schema is decorative: minimal APIs run no body
        // validation unless it is wired up, and this application does not wire
        // it. A hand-written request omitting `files` binds to zero, which is
        // the value that skips the count check — so the one field that stops a
        // prefix taking more than the row covered is switchable off by leaving
        // it out. Nothing legitimate sends zero.
        if (request.Files <= 0)
        {
            return Bad("Say how many files that folder holds, so the catalogue can be checked against it.");
        }

        // A path, not a folder name. Refused here rather than sanitised, because
        // the only caller that sends one is a broken one and quietly correcting
        // it would replace an album nobody named.
        if (request.Folder.Contains("..", StringComparison.Ordinal) || Path.IsPathRooted(request.Folder))
        {
            return Bad("A library folder, relative to the library root.");
        }

        return AcquireAsync(
            new AcquireRequest(
                provider, albumId, caller.ActorId, new HeldFolder(request.Folder.Trim('/'), request.Files), request.Confirmed),
            acquisition,
            cancellationToken);
    }

    internal static Task<Results<Accepted<DownloadJobResponse>, Ok<AlbumUpgrade>, ProblemHttpResult>> DownloadTrack(
        string provider,
        string albumId,
        string trackId,
        AcquisitionService acquisition,
        ICallerContext caller,
        CancellationToken cancellationToken) =>
        AcquireAsync(
            new AcquireRequest(provider, albumId, caller.ActorId, TrackId: trackId),
            acquisition,
            cancellationToken);

    private static async Task<Results<Accepted<DownloadJobResponse>, Ok<AlbumUpgrade>, ProblemHttpResult>> AcquireAsync(
        AcquireRequest request,
        AcquisitionService acquisition,
        CancellationToken cancellationToken)
    {
        try
        {
            var outcome = await acquisition.RequestAsync(request, cancellationToken).ConfigureAwait(false);

            return outcome switch
            {
                { Job: { } job } => TypedResults.Accepted($"/api/acquire/downloads/{job.Id}", AcquisitionService.Describe(job)),
                { Refused: { } refusal } => TypedResults.Ok(refusal),
                { Problem: { } problem } => TypedResults.Problem(problem.Detail, statusCode: problem.Status, title: problem.Title),
                _ => throw new InvalidOperationException("An acquire request came to nothing."),
            };
        }
        catch (ProviderException cause)
        {
            return Refused(cause);
        }
    }

    internal static async Task<Ok<IReadOnlyList<DownloadJobResponse>>> ListDownloads(
        FonotecaDbContext db,
        IClock clock,
        CancellationToken cancellationToken)
    {
        var since = clock.UtcNow.AddDays(-1);

        var jobs = await db.DownloadJobs
            .AsNoTracking()
            .Where(job => job.UpdatedUtc >= since
                || job.State == DownloadJobState.Queued
                || job.State == DownloadJobState.Preparing
                || job.State == DownloadJobState.Importing)
            .OrderByDescending(job => job.CreatedUtc)
            .Take(100)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return TypedResults.Ok<IReadOnlyList<DownloadJobResponse>>([.. jobs.Select(AcquisitionService.Describe)]);
    }

    internal static async Task<Results<Ok<DownloadJobResponse>, NotFound>> GetDownload(
        Guid id,
        FonotecaDbContext db,
        CancellationToken cancellationToken) =>
        await db.DownloadJobs.AsNoTracking().FirstOrDefaultAsync(job => job.Id == id, cancellationToken).ConfigureAwait(false)
            is { } job
            ? TypedResults.Ok(AcquisitionService.Describe(job))
            : TypedResults.NotFound();

    internal static async Task<Results<NoContent, NotFound, ProblemHttpResult>> CancelDownload(
        Guid id,
        AcquisitionService acquisition,
        CancellationToken cancellationToken) =>
        await acquisition.CancelAsync(id, cancellationToken).ConfigureAwait(false) switch
        {
            null => TypedResults.NotFound(),
            false => TypedResults.Problem(
                "The files are being copied into the library; that part cannot be stopped.",
                statusCode: StatusCodes.Status409Conflict,
                title: "Already importing"),
            true => TypedResults.NoContent(),
        };

    private static Task<Results<Accepted<DownloadJobResponse>, Ok<AlbumUpgrade>, ProblemHttpResult>> Bad(string detail) =>
        Task.FromResult<Results<Accepted<DownloadJobResponse>, Ok<AlbumUpgrade>, ProblemHttpResult>>(
            TypedResults.Problem(detail, statusCode: StatusCodes.Status400BadRequest));

    /// <summary>
    /// The two provider failures, mapped to the two statuses a caller acts on
    /// differently.
    /// </summary>
    /// <remarks>
    /// 502 for unavailable, because it is genuinely upstream and trying again
    /// later is the right response. 400 for rejected, because something here has
    /// to change first — an expired token, a missing secret — and the message
    /// names it.
    /// </remarks>
    private static ProblemHttpResult Refused(ProviderException cause) =>
        TypedResults.Problem(
            cause.Message,
            statusCode: cause switch
            {
                ProviderUnavailableException => StatusCodes.Status502BadGateway,
                UnknownProviderException => StatusCodes.Status404NotFound,
                _ => StatusCodes.Status400BadRequest,
            },
            title: $"{cause.Provider} could not answer");
}
