using Fonoteca.Library.Organise;
using Fonoteca.Listening.Accounts;
using Fonoteca.WebApi.Accounts;
using Fonoteca.WebApi.Session;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Routing;

namespace Fonoteca.WebApi.Library;

/// <summary>
/// What the file manager does to the entries of a folder: rename and move to the trash (an administrator's), and
/// receive an upload (the upload role). An entry is named by its folder and its name, or is the folder itself when
/// no name is given, so what the catalogue does not hold (a booklet, a cover) can be acted on too.
/// </summary>
internal static class FileManagerEndpoints
{
    public static void MapFileManagerEndpoints(this IEndpointRouteBuilder api)
    {
        var folders = api.MapGroup("/library/folders/{id}");
        folders.MapPost("/rename", RenameAsync).Produces<ManagedChange>();
        folders.MapPost("/trash", TrashAsync).Produces<ManagedChange>();
        folders.MapPost("/files", UploadAsync).Produces<ManagedChange>();
    }

    /// <param name="Name">The entry in the folder; none renames the folder itself.</param>
    internal sealed record RenameRequest(string? Name, string NewName);

    internal sealed record TrashRequest(string? Name);

    private static Task<IResult> RenameAsync(HttpContext context, IFileManager manager, string id, RenameRequest body) =>
        ActAsync(context, AccountRoles.Admin, () =>
            manager.RenameAsync(id, body.Name, body.NewName, Name(context), CatalogueRequest.ScopeOf(context), context.RequestAborted));

    private static Task<IResult> TrashAsync(HttpContext context, IFileManager manager, string id, TrashRequest body) =>
        ActAsync(context, AccountRoles.Admin, () =>
            manager.TrashAsync(id, body.Name, Name(context), CatalogueRequest.ScopeOf(context), context.RequestAborted));

    /// <summary>A raw body, not a form: a form buffers an album twice, once into a temporary file.</summary>
    private static Task<IResult> UploadAsync(HttpContext context, IFileManager manager, string id, string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return Task.FromResult(Problems.Refused(StatusCodes.Status400BadRequest, "A file name is needed"));
        }

        return ActAsync(context, AccountRoles.Upload, () =>
        {
            // An album's files are larger than the server's default body limit; the account's role is the bound.
            if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit)
            {
                limit.MaxRequestBodySize = null;
            }

            return manager.UploadAsync(id, name, context.Request.Body, context.Request.ContentLength, Name(context), CatalogueRequest.ScopeOf(context), context.RequestAborted);
        });
    }

    private static async Task<IResult> ActAsync(HttpContext context, AccountRoles role, Func<Task<ManagedChange?>> act)
    {
        var account = SignedInFilter.AccountOf(context);
        if (!account.IsAdmin && !(role != AccountRoles.Admin && Problems.Has(account, role)))
        {
            return Problems.Forbidden();
        }

        try
        {
            return await act().ConfigureAwait(false) is { } change
                ? Results.Ok(change)
                : Problems.Refused(StatusCodes.Status404NotFound, "No such folder");
        }
        catch (FileManagerRefusedException refused)
        {
            return Problems.Refused(
                refused.Refusal switch
                {
                    ManageRefusal.InvalidName => StatusCodes.Status400BadRequest,
                    ManageRefusal.NotOnDisk => StatusCodes.Status404NotFound,
                    ManageRefusal.Linked => StatusCodes.Status403Forbidden,
                    ManageRefusal.NoTrash => StatusCodes.Status409Conflict,
                    ManageRefusal.Exists => StatusCodes.Status409Conflict,
                    _ => StatusCodes.Status422UnprocessableEntity,
                },
                refused.Message);
        }
    }

    private static string Name(HttpContext context) => SignedInFilter.AccountOf(context).Username;
}
