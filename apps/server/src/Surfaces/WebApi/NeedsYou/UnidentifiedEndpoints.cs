using Fonoteca.Library.Identify;
using Fonoteca.Library.Needs;
using Fonoteca.Library.Organise;
using Fonoteca.Library.Writing;
using Fonoteca.WebApi.Accounts;
using Fonoteca.WebApi.Library;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Fonoteca.WebApi.NeedsYou;

/// <summary>
/// The folders no album holds, answered in two steps: choose the album (candidates, then the folder beside a
/// disc of one) and check the files (what filing changes, then the answer). Reading is any account's;
/// answering is an administrator's, as in the other queues.
/// </summary>
internal static class UnidentifiedEndpoints
{
    public static void MapUnidentifiedEndpoints(this IEndpointRouteBuilder needsYou)
    {
        var unidentified = needsYou.MapGroup("/unidentified");
        QueueEndpoints.MapReading<UnidentifiedQuestion, IUnidentifiedFolders>(
            unidentified, (source, token) => source.ListAsync(token), (source, id, token) => source.FindAsync(id, token));
        unidentified.MapGet("/{id}/candidates", CandidatesAsync).Produces<IReadOnlyList<Fonoteca.Sdk.MusicBrainz.MusicBrainzReleaseHit>>();
        unidentified.MapGet("/{id}/compare", CompareAsync).Produces<FolderComparison>();
        unidentified.MapGet("/{id}/preview", PreviewAsync).Produces<FilingPlan>();
        unidentified.MapPost("/{id}/skip", SkipAsync).Produces<Answered>();
        unidentified.MapPost("/{id}/decision", FileAsync).Produces<Answered>();
        unidentified.MapPost("/{id}/write", WriteAsync).Produces<FilingWriteResult>();
        unidentified.MapPost("/{id}/not-an-album", NotAnAlbumAsync).Produces<Answered>();
    }

    /// <param name="Disc">From 1.</param>
    /// <param name="LeftOut">Ids of the files that stay out of the filing.</param>
    internal sealed record FileFolderRequest(Guid Release, int Disc, IReadOnlyList<string>? LeftOut);

    private static Task<IResult> CandidatesAsync(HttpContext context, IUnidentifiedFolders folders, string id, string? q) =>
        CatalogueRequest.RefuseText(q) is { } refused
            ? Task.FromResult(refused)
            : AskAsync(() => folders.SearchReleasesAsync(id, q, context.RequestAborted));

    private static Task<IResult> CompareAsync(HttpContext context, IUnidentifiedFolders folders, string id, Guid? release, int? disc) =>
        release is not { } named || disc is <= 0
            ? Task.FromResult(Problems.Refused(StatusCodes.Status400BadRequest, "A release id is needed, and a disc counts from 1"))
            : AskAsync(() => folders.CompareAsync(id, named, disc, context.RequestAborted));

    private static Task<IResult> PreviewAsync(HttpContext context, IUnidentifiedFolders folders, string id, Guid? release, int? disc, string[]? leftOut) =>
        release is not { } named || disc is <= 0
            ? Task.FromResult(Problems.Refused(StatusCodes.Status400BadRequest, "A release id is needed, and a disc counts from 1"))
            : AskAsync(() => folders.PlanAsync(id, new(named, disc ?? 1, leftOut ?? []), context.RequestAborted));

    private static Task<IResult> SkipAsync(HttpContext context, IUnidentifiedFolders folders, string id) =>
        AskAsync(() => folders.SkipAsync(id, context.RequestAborted));

    private static Task<IResult> FileAsync(HttpContext context, IUnidentifiedFolders folders, string id, FileFolderRequest body) =>
        QueueEndpoints.AdminRefusal(context) is { } refused ? Task.FromResult(refused)
        : body.Disc <= 0 ? Task.FromResult(Problems.Refused(StatusCodes.Status400BadRequest, "A disc counts from 1"))
        : AskAsync(() => folders.FileAsync(id, new(body.Release, body.Disc, body.LeftOut ?? []), context.RequestAborted));

    /// <summary>Carries out the kept filing again: after writes were off, or after the folder's place was taken.</summary>
    private static Task<IResult> WriteAsync(HttpContext context, IUnidentifiedFolders folders, string id) =>
        QueueEndpoints.AdminRefusal(context) is { } refused ? Task.FromResult(refused)
        : AskAsync(() => folders.WriteFiledAsync(id, context.RequestAborted));

    private static Task<IResult> NotAnAlbumAsync(HttpContext context, IUnidentifiedFolders folders, string id) =>
        QueueEndpoints.AdminRefusal(context) is { } refused ? Task.FromResult(refused)
        : AskAsync(() => folders.RefuseAsync(id, context.RequestAborted));

    /// <summary>The answer, 404 where the folder is not open, and a refusal as the problem it is.</summary>
    private static async Task<IResult> AskAsync<TAnswer>(Func<Task<TAnswer?>> ask)
        where TAnswer : class
    {
        try
        {
            return await ask().ConfigureAwait(false) is { } answer ? Results.Ok(answer) : QueueEndpoints.NotOpen();
        }
        catch (FilingRefusedException refused)
        {
            return refused.Refusal switch
            {
                FilingRefusal.UnknownRelease => Problems.Refused(StatusCodes.Status404NotFound, "MusicBrainz has no such release"),
                FilingRefusal.UnknownDisc => Problems.Refused(StatusCodes.Status404NotFound, "The release has no such disc"),
                FilingRefusal.UnknownFile => Problems.Refused(StatusCodes.Status400BadRequest, "A file named to leave out is not in the folder"),
                FilingRefusal.FilesWithoutTrack => Problems.Refused(StatusCodes.Status422UnprocessableEntity, "Some files have no track on the disc: leave them out first"),
                FilingRefusal.TagsRefused => Problems.Refused(StatusCodes.Status422UnprocessableEntity, "The release states a tag that no file can hold"),
                _ => Problems.Refused(StatusCodes.Status503ServiceUnavailable, "MusicBrainz cannot be asked now"),
            };
        }
        catch (FileManagerRefusedException refused)
        {
            return Problems.Refused(StatusCodes.Status409Conflict, refused.Message);
        }
    }
}
