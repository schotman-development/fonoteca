using Fonoteca.Library.Lists;
using Fonoteca.Library.Playlists;
using Fonoteca.WebApi.Accounts;
using Fonoteca.WebApi.Library;
using Fonoteca.WebApi.Session;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Fonoteca.WebApi.Playlists;

/// <summary>
/// The playlists, which are m3u8 files at the top of the first music root (see the Library's
/// <c>ILibraryPlaylists</c>). Every signed-in account sees the public ones and its own and changes the ones
/// it may; a change is refused (409) while file writes are off or the root looks unmounted, except
/// saving a smart playlist, which is then a dry run that says so.
/// </summary>
internal static class PlaylistEndpoints
{
    public const int MostSongsAtOnce = 1000;
    private const int MostNameLength = 200;

    public static void MapPlaylistEndpoints(this IEndpointRouteBuilder api)
    {
        var playlists = api.MapGroup("/playlists");
        playlists.MapGet("/", ListAsync).Produces<PlaylistList>();
        playlists.MapPost("/", CreateAsync).Produces<PlaylistView>();
        playlists.MapGet("/smart/fields", FieldsAsync).Produces<IReadOnlyList<SmartField>>();
        playlists.MapPost("/smart", CreateSmartAsync).Produces<SmartSaveView>();
        playlists.MapPost("/smart/preview", PreviewAsync).Produces<SmartPreviewView>();

        var one = playlists.MapGroup("/{id}");
        one.MapGet("/", GetAsync).Produces<PlaylistView>();
        one.MapPatch("/", EditAsync).Produces<PlaylistView>();
        one.MapDelete("/", DeleteAsync);
        one.MapPost("/songs", AddSongsAsync).Produces<PlaylistView>();
        one.MapDelete("/lines/{position:int}", RemoveLineAsync).Produces<PlaylistView>();
        one.MapPut("/order", ReorderAsync).Produces<PlaylistView>();
        one.MapPut("/rules", SaveRulesAsync).Produces<SmartSaveView>();
        one.MapGet("/improvements", ImprovementsAsync).Produces<ImprovementsView>();
        one.MapPost("/improvements/{kind}", ImproveAsync).Produces<ImprovedView>();
    }

    internal sealed record NewPlaylistRequest(string? Name);

    /// <param name="Comment">An empty text takes the comment away.</param>
    internal sealed record EditRequest(string? Name, string? Comment, bool? IsPublic);

    internal sealed record SongsRequest(IReadOnlyList<string>? SongIds);

    /// <param name="Order">Every current position once, in the new order.</param>
    internal sealed record OrderRequest(IReadOnlyList<int>? Order);

    internal sealed record NewSmartRequest(string? Name, SmartRules? Rules);

    internal sealed record RulesRequest(SmartRules? Rules);

    private static async Task<IResult> ListAsync(HttpContext context, ILibraryPlaylists playlists)
    {
        var username = Username(context);
        var visible = (await playlists.GetAllAsync(CatalogueRequest.ScopeOf(context), context.RequestAborted).ConfigureAwait(false))
            .Where(record => record.Summary.IsVisibleTo(username))
            .Select(record => PlaylistItem.Of(record.Summary))
            .ToList();
        return Results.Ok(new PlaylistList(visible.Count, visible));
    }

    private static Task<IResult> GetAsync(HttpContext context, ILibraryPlaylists playlists, string id) =>
        GuardAsync(async () => await FindVisibleAsync(context, playlists, id).ConfigureAwait(false) is { } record
            ? Results.Ok(PlaylistView.Of(record))
            : NoSuchPlaylist());

    private static Task<IResult> CreateAsync(HttpContext context, ILibraryPlaylists playlists, NewPlaylistRequest body) =>
        GuardAsync(async () => NameProblem(body.Name) ?? Results.Ok(PlaylistView.Of(
            await playlists.CreateAsync(body.Name!.Trim(), owner: null, isPrivate: false, context.RequestAborted).ConfigureAwait(false))));

    private static Task<IResult> EditAsync(HttpContext context, ILibraryPlaylists playlists, string id, EditRequest body) =>
        ChangeAsync(context, playlists, id, _ => new PlaylistChange { Name = body.Name?.Trim(), Comment = body.Comment, IsPublic = body.IsPublic }, body.Name is null ? null : NameProblem(body.Name));

    private static Task<IResult> AddSongsAsync(HttpContext context, ILibraryPlaylists playlists, ILibraryLists library, string id, SongsRequest body) =>
        GuardAsync(async () =>
        {
            if (body.SongIds is not { Count: > 0 and <= MostSongsAtOnce } songIds)
            {
                return Problems.Refused(StatusCodes.Status400BadRequest, $"From 1 to {MostSongsAtOnce} song ids are needed");
            }

            var held = await library.FindSongsAsync([.. songIds.Distinct()], CatalogueRequest.ScopeOf(context), context.RequestAborted).ConfigureAwait(false);
            return held.Count != songIds.Distinct().Count()
                ? Problems.Refused(StatusCodes.Status404NotFound, "No such song")
                : await ChangeAsync(context, playlists, id, record => new PlaylistChange { Keys = [.. record.Lines.Select(line => line.Key), .. songIds] }, null).ConfigureAwait(false);
        });

    private static Task<IResult> RemoveLineAsync(HttpContext context, ILibraryPlaylists playlists, string id, int position) =>
        GuardAsync(async () =>
        {
            if (await FindVisibleAsync(context, playlists, id).ConfigureAwait(false) is not { } record)
            {
                return NoSuchPlaylist();
            }

            return position < 0 || position >= record.Lines.Count
                ? Problems.Refused(StatusCodes.Status404NotFound, "No such line")
                : await ChangeAsync(context, playlists, id, current => new PlaylistChange { Keys = [.. current.Lines.Where((_, at) => at != position).Select(line => line.Key)] }, null).ConfigureAwait(false);
        });

    private static Task<IResult> ReorderAsync(HttpContext context, ILibraryPlaylists playlists, string id, OrderRequest body) =>
        GuardAsync(async () =>
        {
            if (await FindVisibleAsync(context, playlists, id).ConfigureAwait(false) is not { } record)
            {
                return NoSuchPlaylist();
            }

            return body.Order is not { } order || !order.Order().SequenceEqual(Enumerable.Range(0, record.Lines.Count))
                ? Problems.Refused(StatusCodes.Status400BadRequest, "The order names every position once")
                : await ChangeAsync(context, playlists, id, current => new PlaylistChange { Keys = [.. order.Select(position => current.Lines[position].Key)] }, null).ConfigureAwait(false);
        });

    private static Task<IResult> DeleteAsync(HttpContext context, ILibraryPlaylists playlists, string id) =>
        GuardAsync(async () =>
        {
            if (await FindVisibleAsync(context, playlists, id).ConfigureAwait(false) is not { } record)
            {
                return NoSuchPlaylist();
            }

            return !record.Summary.IsChangeableBy(Username(context))
                ? Problems.Forbidden()
                : await playlists.DeleteAsync(id, context.RequestAborted).ConfigureAwait(false) ? Results.NoContent() : NoSuchPlaylist();
        });

    private static async Task<IResult> FieldsAsync(HttpContext context, ILibraryPlaylists playlists) =>
        Results.Ok(await playlists.GetSmartFieldsAsync(CatalogueRequest.ScopeOf(context), context.RequestAborted).ConfigureAwait(false));

    private static Task<IResult> PreviewAsync(HttpContext context, ILibraryPlaylists playlists, RulesRequest body) =>
        GuardAsync(async () => body.Rules is null
            ? Problems.Refused(StatusCodes.Status400BadRequest, "Rules are needed")
            : Results.Ok(SmartPreviewView.Of(await playlists.PreviewAsync(body.Rules, CatalogueRequest.ScopeOf(context), context.RequestAborted).ConfigureAwait(false))));

    private static Task<IResult> CreateSmartAsync(HttpContext context, ILibraryPlaylists playlists, NewSmartRequest body) =>
        GuardAsync(async () => NameProblem(body.Name) ?? (body.Rules is null
            ? Problems.Refused(StatusCodes.Status400BadRequest, "Rules are needed")
            : SavedView(await playlists.CreateSmartAsync(body.Name!.Trim(), body.Rules, owner: null, CatalogueRequest.ScopeOf(context), context.RequestAborted).ConfigureAwait(false))));

    private static Task<IResult> SaveRulesAsync(HttpContext context, ILibraryPlaylists playlists, string id, RulesRequest body) =>
        GuardAsync(async () =>
        {
            if (await FindVisibleAsync(context, playlists, id).ConfigureAwait(false) is not { } record)
            {
                return NoSuchPlaylist();
            }

            if (!record.Summary.IsChangeableBy(Username(context)))
            {
                return Problems.Forbidden();
            }

            if (body.Rules is null)
            {
                return Problems.Refused(StatusCodes.Status400BadRequest, "Rules are needed");
            }

            return await playlists.SaveRulesAsync(id, body.Rules, CatalogueRequest.ScopeOf(context), context.RequestAborted).ConfigureAwait(false) is { } saved
                ? SavedView(saved)
                : Problems.Refused(StatusCodes.Status404NotFound, "No such smart playlist");
        });

    private static Task<IResult> ImprovementsAsync(HttpContext context, ILibraryPlaylists playlists, IPlaylistImprovements improvements, string id) =>
        GuardAsync(async () =>
        {
            if (await FindVisibleAsync(context, playlists, id).ConfigureAwait(false) is null)
            {
                return NoSuchPlaylist();
            }

            return await improvements.FindAsync(id, CatalogueRequest.AccountIdOf(context), CatalogueRequest.ScopeOf(context), context.RequestAborted).ConfigureAwait(false) is { } found
                ? Results.Ok(ImprovementsView.Of(found))
                : Problems.Refused(StatusCodes.Status409Conflict, "The songs of a smart playlist are its rules' to choose");
        });

    private static Task<IResult> ImproveAsync(HttpContext context, ILibraryPlaylists playlists, IPlaylistImprovements improvements, string id, string kind) =>
        GuardAsync(async () =>
        {
            if (await FindVisibleAsync(context, playlists, id).ConfigureAwait(false) is not { } record)
            {
                return NoSuchPlaylist();
            }

            if (!record.Summary.IsChangeableBy(Username(context)))
            {
                return Problems.Forbidden();
            }

            var scope = CatalogueRequest.ScopeOf(context);
            var count = kind switch
            {
                "missing-files" => await improvements.RelinkMissingFilesAsync(id, scope, context.RequestAborted).ConfigureAwait(false),
                "duplicates" => await improvements.RemoveDuplicatesAsync(id, scope, context.RequestAborted).ConfigureAwait(false),
                _ => (int?)-1,
            };
            if (count == -1)
            {
                return Problems.Refused(StatusCodes.Status400BadRequest, "Only missing-files and duplicates are applied here; a better copy is a download");
            }

            return await playlists.FindAsync(id, scope, context.RequestAborted).ConfigureAwait(false) is { } after && count is { } changed
                ? Results.Ok(new ImprovedView(changed, PlaylistView.Of(after)))
                : NoSuchPlaylist();
        });

    private static Task<IResult> ChangeAsync(HttpContext context, ILibraryPlaylists playlists, string id, Func<PlaylistRecord, PlaylistChange> change, IResult? refusal = null) =>
        GuardAsync(async () =>
        {
            if (refusal is not null)
            {
                return refusal;
            }

            if (await FindVisibleAsync(context, playlists, id).ConfigureAwait(false) is not { } record)
            {
                return NoSuchPlaylist();
            }

            if (!record.Summary.IsChangeableBy(Username(context)))
            {
                return Problems.Forbidden();
            }

            return await playlists.ChangeAsync(id, CatalogueRequest.ScopeOf(context), current => Task.FromResult(change(current)), context.RequestAborted).ConfigureAwait(false) is { } changed
                ? Results.Ok(PlaylistView.Of(changed))
                : NoSuchPlaylist();
        });

    private static async Task<PlaylistRecord?> FindVisibleAsync(HttpContext context, ILibraryPlaylists playlists, string id) =>
        await playlists.FindAsync(id, CatalogueRequest.ScopeOf(context), context.RequestAborted).ConfigureAwait(false) is { } record
        && record.Summary.IsVisibleTo(Username(context))
            ? record
            : null;

    private static IResult SavedView(SmartSaveResult saved) => Results.Ok(new SmartSaveView(
        saved.Written,
        saved.Preview.Songs.Count,
        (int)saved.Preview.Duration.TotalSeconds,
        saved.Playlist is { } playlist ? PlaylistView.Of(playlist) : null));

    private static async Task<IResult> GuardAsync(Func<Task<IResult>> act)
    {
        try
        {
            return await act().ConfigureAwait(false);
        }
        catch (PlaylistRefusedException refused)
        {
            return Problems.Refused(refused.Refusal == PlaylistRefusal.BadRules ? StatusCodes.Status400BadRequest : StatusCodes.Status409Conflict, refused.Message);
        }
    }

    private static IResult? NameProblem(string? name) =>
        string.IsNullOrWhiteSpace(name) || name.Trim().Length > MostNameLength || name.Any(char.IsControl)
            ? Problems.Refused(StatusCodes.Status400BadRequest, $"A name of 1 to {MostNameLength} characters, without control characters, is needed")
            : null;

    private static IResult NoSuchPlaylist() => Problems.Refused(StatusCodes.Status404NotFound, "No such playlist");

    private static string Username(HttpContext context) => SignedInFilter.AccountOf(context).Username;
}
