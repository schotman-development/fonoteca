using Fonoteca.Acquisition.Download;
using Fonoteca.Sdk.Downloads;
using Fonoteca.WebApi.Accounts;
using Fonoteca.WebApi.Session;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Fonoteca.WebApi.Downloads;

/// <summary>
/// Albums from providers into the library, for an administrator: what spends bandwidth, and may spend
/// money at a provider, is not for everybody who may listen.
/// </summary>
internal static class DownloadEndpoints
{
    private const int MaximumQueryLength = 200;

    public static void MapDownloadEndpoints(this IEndpointRouteBuilder api)
    {
        var downloads = api.MapGroup("/downloads");
        downloads.MapGet("/providers", ProvidersAsync);
        downloads.MapGet("/providers/{providerId}/albums", SearchAsync);
        downloads.MapGet("/providers/{providerId}/albums/{albumId}", AlbumAsync);
        downloads.MapGet("/", ListAsync);
        downloads.MapPost("/", StartAsync);
        downloads.MapGet("/{id:guid}", FindAsync);
        downloads.MapPost("/{id:guid}/answer", AnswerAsync);
        downloads.MapDelete("/{id:guid}", CancelAsync);
    }

    /// <param name="TrackIds">Null is the whole album.</param>
    internal sealed record NewDownload(string? ProviderId, string? AlbumId, IReadOnlyList<string>? TrackIds);

    internal sealed record Answer(bool FileAnyway);

    private static Task<IResult> ProvidersAsync(HttpContext context, IDownloads downloads) =>
        AdminAsync(context, async () => Results.Ok(await downloads.GetProvidersAsync(context.RequestAborted).ConfigureAwait(false)));

    private static Task<IResult> SearchAsync(string providerId, string? query, HttpContext context, IDownloads downloads) =>
        AdminAsync(context, async () =>
        {
            if (string.IsNullOrWhiteSpace(query) || query.Length > MaximumQueryLength)
            {
                return Problems.Refused(StatusCodes.Status400BadRequest, $"A search text of 1 to {MaximumQueryLength} characters is needed");
            }

            return await downloads.SearchAsync(providerId, query, context.RequestAborted).ConfigureAwait(false) is { } albums
                ? Results.Ok(albums)
                : NoSuchProvider();
        });

    private static Task<IResult> AlbumAsync(string providerId, string albumId, HttpContext context, IDownloads downloads) =>
        AdminAsync(context, async () =>
            await downloads.FindAlbumAsync(providerId, albumId, context.RequestAborted).ConfigureAwait(false) is { } album
                ? Results.Ok(album)
                : Problems.Refused(StatusCodes.Status404NotFound, "No such provider or album"));

    private static Task<IResult> ListAsync(HttpContext context, IDownloads downloads) =>
        AdminAsync(context, async () => Results.Ok(await downloads.GetAllAsync(context.RequestAborted).ConfigureAwait(false)));

    private static Task<IResult> FindAsync(Guid id, HttpContext context, IDownloads downloads) =>
        AdminAsync(context, async () =>
            await downloads.FindAsync(id, context.RequestAborted).ConfigureAwait(false) is { } job
                ? Results.Ok(job)
                : NoSuchDownload());

    private static Task<IResult> StartAsync(NewDownload request, HttpContext context, IDownloads downloads) =>
        AdminAsync(context, async () =>
        {
            if (string.IsNullOrEmpty(request.ProviderId) || string.IsNullOrEmpty(request.AlbumId))
            {
                return Problems.Refused(StatusCodes.Status400BadRequest, "A provider and an album are needed");
            }

            var started = await downloads.StartAsync(request.ProviderId, request.AlbumId, request.TrackIds, context.RequestAborted).ConfigureAwait(false);
            return started.Outcome switch
            {
                StartOutcome.Started => Results.Accepted($"/api/downloads/{started.Job!.Id}", started.Job),
                StartOutcome.NoSuchProvider => NoSuchProvider(),
                StartOutcome.NoSuchAlbum => Problems.Refused(StatusCodes.Status404NotFound, "No such album"),
                StartOutcome.NoSuchTrack => Problems.Refused(StatusCodes.Status400BadRequest, "A track asked for is not on the album, or is not on offer"),
                StartOutcome.BadId => Problems.Refused(StatusCodes.Status400BadRequest, "An id is blank, too long or not usable"),
                StartOutcome.CannotDownload => Results.Problem(
                    statusCode: StatusCodes.Status409Conflict,
                    title: "The provider cannot download",
                    detail: started.Problem),
                _ => Results.Json(started.Job, statusCode: StatusCodes.Status409Conflict),
            };
        });

    private static Task<IResult> AnswerAsync(Guid id, Answer request, HttpContext context, IDownloads downloads) =>
        AdminAsync(context, async () =>
            await downloads.AnswerAsync(id, request.FileAnyway, context.RequestAborted).ConfigureAwait(false) switch
            {
                AnswerOutcome.Done => Results.NoContent(),
                AnswerOutcome.NoSuchDownload => NoSuchDownload(),
                _ => Problems.Refused(StatusCodes.Status409Conflict, "The download is not asking"),
            });

    private static Task<IResult> CancelAsync(Guid id, HttpContext context, IDownloads downloads) =>
        AdminAsync(context, async () =>
        {
            if (await downloads.FindAsync(id, context.RequestAborted).ConfigureAwait(false) is null)
            {
                return NoSuchDownload();
            }

            return await downloads.CancelAsync(id, context.RequestAborted).ConfigureAwait(false)
                ? Results.NoContent()
                : Problems.Refused(StatusCodes.Status409Conflict, "The download is not under way");
        });

    /// <summary>Runs the action for an administrator, and answers a provider that failed as a gateway would.</summary>
    private static async Task<IResult> AdminAsync(HttpContext context, Func<Task<IResult>> action)
    {
        if (!SignedInFilter.AccountOf(context).IsAdmin)
        {
            return Problems.Forbidden();
        }

        try
        {
            return await action().ConfigureAwait(false);
        }
        catch (ProviderException failed)
        {
            return Problems.Refused(StatusCodes.Status502BadGateway, failed.Message);
        }
    }

    private static IResult NoSuchProvider() => Problems.Refused(StatusCodes.Status404NotFound, "No such provider");

    private static IResult NoSuchDownload() => Problems.Refused(StatusCodes.Status404NotFound, "No such download");
}
