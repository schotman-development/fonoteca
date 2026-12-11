using Fonoteca.Library.Writing;
using Fonoteca.Listening.Accounts;
using Fonoteca.WebApi.Accounts;
using Fonoteca.WebApi.Session;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Fonoteca.WebApi.Library;

/// <summary>
/// Tag edits for one file or an album, the plan of what they change, what happened to an album's files and
/// stepping back. A person with the cover art role (or an administrator) edits; stepping back is an administrator's.
/// With the server's file writes off an edit is recorded as a dry run and no file moves.
/// </summary>
internal static class WritingEndpoints
{
    public static void MapWritingEndpoints(this IEndpointRouteBuilder api)
    {
        var files = api.MapGroup("/library/files/{id}/tags");
        files.MapPut("/", WriteFileAsync).Produces<TagWriteResult>();
        files.MapPost("/plan", PlanFileAsync).Produces<TagPlan>();

        var albums = api.MapGroup("/library/albums/{id}");
        albums.MapPut("/tags", WriteAlbumAsync).Produces<TagWriteResult>();
        albums.MapPost("/tags/plan", PlanAlbumAsync).Produces<TagPlan>();
        albums.MapGet("/history", HistoryAsync).Produces<IReadOnlyList<HistoryEntry>>();
        albums.MapPost("/undo", UndoAsync).Produces<UndoResult>();
    }

    /// <param name="Edits">By field name: the values to set, an empty list to remove, a field left out is left alone.</param>
    internal sealed record FileTagsRequest(Dictionary<string, string[]?>? Edits);

    /// <param name="Album">Set on every file.</param>
    /// <param name="Files">By song id: what only that file changes.</param>
    internal sealed record AlbumTagsRequest(Dictionary<string, string[]?>? Album, Dictionary<string, Dictionary<string, string[]?>>? Files);

    /// <param name="EntryId">The history entry to step back to, with every later one.</param>
    internal sealed record UndoRequest(long EntryId);

    private static Task<IResult> WriteFileAsync(HttpContext context, ILibraryWriting writing, string id, FileTagsRequest body) =>
        EditAsync(context, body.Edits, async edit =>
            await writing.WriteFileAsync(id, edit, Name(context), CatalogueRequest.ScopeOf(context), context.RequestAborted).ConfigureAwait(false) is { } result
                ? Results.Ok(result)
                : NoSuchFile());

    private static Task<IResult> PlanFileAsync(HttpContext context, ILibraryWriting writing, string id, FileTagsRequest body) =>
        EditAsync(context, body.Edits, async edit =>
            await writing.PlanFileAsync(id, edit, CatalogueRequest.ScopeOf(context), context.RequestAborted).ConfigureAwait(false) is { } plan
                ? Results.Ok(plan)
                : NoSuchFile());

    private static Task<IResult> WriteAlbumAsync(HttpContext context, ILibraryWriting writing, string id, AlbumTagsRequest body) =>
        AlbumEditAsync(context, body, async edit =>
            await writing.WriteAlbumAsync(id, edit, Name(context), CatalogueRequest.ScopeOf(context), context.RequestAborted).ConfigureAwait(false) is { } result
                ? Results.Ok(result)
                : NoSuchAlbum());

    private static Task<IResult> PlanAlbumAsync(HttpContext context, ILibraryWriting writing, string id, AlbumTagsRequest body) =>
        AlbumEditAsync(context, body, async edit =>
            await writing.PlanAlbumAsync(id, edit, CatalogueRequest.ScopeOf(context), context.RequestAborted).ConfigureAwait(false) is { } plan
                ? Results.Ok(plan)
                : NoSuchAlbum());

    private static async Task<IResult> HistoryAsync(HttpContext context, ILibraryWriting writing, string id) =>
        await writing.GetHistoryAsync(id, CatalogueRequest.ScopeOf(context), context.RequestAborted).ConfigureAwait(false) is { } history
            ? Results.Ok(history)
            : NoSuchAlbum();

    private static async Task<IResult> UndoAsync(HttpContext context, ILibraryWriting writing, string id, UndoRequest body)
    {
        if (!SignedInFilter.AccountOf(context).IsAdmin)
        {
            return Problems.Forbidden();
        }

        return await writing.UndoAsync(id, body.EntryId, CatalogueRequest.ScopeOf(context), context.RequestAborted).ConfigureAwait(false) is { } result
            ? Results.Ok(result)
            : Problems.Refused(StatusCodes.Status404NotFound, "No such album, or the entry is not in its history");
    }

    private static Task<IResult> AlbumEditAsync(HttpContext context, AlbumTagsRequest body, Func<AlbumEdit, Task<IResult>> act)
    {
        if (!MayEdit(context))
        {
            return Task.FromResult(Problems.Forbidden());
        }

        var files = new Dictionary<string, TagSet>();
        foreach (var (songId, fields) in body.Files ?? [])
        {
            if (Parse(fields, out var parsed) is { } refused)
            {
                return Task.FromResult(refused);
            }

            files[songId] = parsed;
        }

        return Parse(body.Album, out var album) is { } bad
            ? Task.FromResult(bad)
            : RefusalsAsync(() => act(new AlbumEdit(album, files)));
    }

    private static Task<IResult> EditAsync(HttpContext context, Dictionary<string, string[]?>? fields, Func<TagSet, Task<IResult>> act) =>
        !MayEdit(context) ? Task.FromResult(Problems.Forbidden())
        : Parse(fields, out var edit) is { } refused ? Task.FromResult(refused)
        : RefusalsAsync(() => act(edit));

    private static async Task<IResult> RefusalsAsync(Func<Task<IResult>> act)
    {
        try
        {
            return await act().ConfigureAwait(false);
        }
        catch (TagEditRefusedException refused)
        {
            return Problems.Refused(StatusCodes.Status400BadRequest, refused.Message);
        }
    }

    /// <summary>A field is named as the type names it, in any case; a name that is no field is refused rather than ignored.</summary>
    private static IResult? Parse(Dictionary<string, string[]?>? fields, out TagSet edit)
    {
        var parsed = new Dictionary<TagField, IReadOnlyList<string>>();
        edit = TagSet.Empty;
        foreach (var (name, values) in fields ?? [])
        {
            if (!Enum.TryParse<TagField>(name, ignoreCase: true, out var field) || !Enum.IsDefined(field) || char.IsDigit(name[0]))
            {
                return Problems.Refused(StatusCodes.Status400BadRequest, $"There is no tag field '{name}'");
            }

            parsed[field] = values ?? [];
        }

        edit = new TagSet(parsed);
        return null;
    }

    private static bool MayEdit(HttpContext context)
    {
        var account = SignedInFilter.AccountOf(context);
        return account.IsAdmin || Problems.Has(account, AccountRoles.CoverArt);
    }

    private static string Name(HttpContext context) => SignedInFilter.AccountOf(context).Username;

    private static IResult NoSuchFile() => Problems.Refused(StatusCodes.Status404NotFound, "No such file");

    private static IResult NoSuchAlbum() => Problems.Refused(StatusCodes.Status404NotFound, "No such album");
}
