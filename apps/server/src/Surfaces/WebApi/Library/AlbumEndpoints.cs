using Fonoteca.Library.Browsing;
using Fonoteca.Library.Catalogue;
using Fonoteca.Library.Catalogue.MusicBrainz;
using Fonoteca.WebApi.Accounts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Fonoteca.WebApi.Library;

/// <summary>The albums listed and opened, one endpoint per tab of the album page; folders of untagged songs are in the list, not opened here.</summary>
internal static class AlbumEndpoints
{
    public static void MapAlbumEndpoints(this IEndpointRouteBuilder api)
    {
        var albums = api.MapGroup("/library/albums");
        albums.MapGet("/", ListAsync).Produces<Page<AlbumListEntry>>();
        albums.MapGet("/{id}", FindAsync).Produces<AlbumView>();
        albums.MapGet("/{id}/editions", EditionsAsync).Produces<EditionsAnswer>();
        albums.MapGet("/{id}/credits", CreditsAsync).Produces<IReadOnlyList<CreditGroup>>();
        albums.MapGet("/{id}/tags", TagsAsync).Produces<AlbumTagsView>();
    }

    internal sealed record AlbumView(AlbumListEntry Entry, TimeSpan Duration, IReadOnlyList<AlbumTrack> Tracks);

    /// <summary>The album's tags beside each file, which is what the Files and tags tab edits.</summary>
    internal sealed record AlbumTagsView(AlbumTags Tags, IReadOnlyList<AlbumTrack> Files);

    private static async Task<IResult> ListAsync(
        HttpContext context,
        ILibraryAlbums albums,
        string? q,
        string? health,
        string? status,
        string? sort,
        int? offset,
        int? count)
    {
        AlbumHealth? healthNamed = null;
        AlbumStatus? statusNamed = null;
        AlbumSort? sortNamed = null;
        if ((CatalogueRequest.RefuseText(q)
            ?? CatalogueRequest.Parse(health, out healthNamed)
            ?? CatalogueRequest.Parse(status, out statusNamed)
            ?? CatalogueRequest.Parse(sort, out sortNamed)) is { } refused)
        {
            return refused;
        }

        var query = new AlbumListQuery(CatalogueRequest.ScopeOf(context))
        {
            Text = q ?? "",
            Health = healthNamed,
            Status = statusNamed,
            Sort = sortNamed ?? AlbumSort.RecentlyAdded,
            Offset = CatalogueRequest.OffsetOf(offset),
            Count = Paging.ClampCount(count),
        };
        return Results.Ok(await albums.GetListAsync(query, context.RequestAborted).ConfigureAwait(false));
    }

    private static async Task<IResult> FindAsync(string id, HttpContext context, ILibraryAlbums albums) =>
        await FindRecordAsync(id, context, albums).ConfigureAwait(false) is { } record
            ? Results.Ok(new AlbumView(record.Entry, record.Duration, record.Tracks))
            : NoSuchAlbum();

    private static async Task<IResult> CreditsAsync(string id, HttpContext context, ILibraryAlbums albums) =>
        await FindRecordAsync(id, context, albums).ConfigureAwait(false) is { } record
            ? Results.Ok(record.CreditGroups)
            : NoSuchAlbum();

    private static async Task<IResult> TagsAsync(string id, HttpContext context, ILibraryAlbums albums) =>
        await FindRecordAsync(id, context, albums).ConfigureAwait(false) is { } record
            ? Results.Ok(new AlbumTagsView(record.Tags, record.Tracks))
            : NoSuchAlbum();

    private static async Task<IResult> EditionsAsync(string id, HttpContext context, ILibraryMusicBrainz musicBrainz) =>
        await musicBrainz.FindEditionsAsync(id, CatalogueRequest.ScopeOf(context), context.RequestAborted).ConfigureAwait(false) is { } editions
            ? Results.Ok(editions)
            : NoSuchAlbum();

    private static Task<AlbumRecord?> FindRecordAsync(string id, HttpContext context, ILibraryAlbums albums) =>
        albums.FindAsync(id, CatalogueRequest.ScopeOf(context), context.RequestAborted);

    private static IResult NoSuchAlbum() => Problems.Refused(StatusCodes.Status404NotFound, "No such album");
}
