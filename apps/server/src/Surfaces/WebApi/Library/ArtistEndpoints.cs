using Fonoteca.Acquisition.Follow;
using Fonoteca.Acquisition.Wanted;
using Fonoteca.Library.Catalogue;
using Fonoteca.Library.Catalogue.MusicBrainz;
using Fonoteca.Library.Insights;
using Fonoteca.WebApi.Accounts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Fonoteca.WebApi.Library;

/// <summary>The artists, listed and opened, within the caller's folders; MusicBrainz's part is asked apart so a page shows the library's at once.</summary>
internal static class ArtistEndpoints
{
    public static void MapArtistEndpoints(this IEndpointRouteBuilder api)
    {
        var artists = api.MapGroup("/library/artists");
        artists.MapGet("/", ListAsync).Produces<Page<ArtistListEntry>>();
        artists.MapGet("/{id}", FindAsync).Produces<ArtistView>();
        artists.MapGet("/{id}/releases", ReleasesAsync).Produces<DiscographyAnswer>();
        artists.MapGet("/{id}/biography", BiographyAsync).Produces<BiographyView>();
    }

    internal sealed record ArtistView(ArtistListEntry Entry, IReadOnlyList<AlbumListEntry> Albums, ArtistFactsAnswer Facts);

    internal sealed record BiographyView(string? Text, BiographySource? Source, ArtistFactsAnswer Facts);

    private static async Task<IResult> ListAsync(
        HttpContext context,
        ILibraryArtists artists,
        IFollows follows,
        string? q,
        string? show,
        string? sort,
        int? offset,
        int? count)
    {
        ArtistShow? showNamed = null;
        ArtistSort? sortNamed = null;
        if ((CatalogueRequest.RefuseText(q)
            ?? CatalogueRequest.Parse(show, out showNamed)
            ?? CatalogueRequest.Parse(sort, out sortNamed)) is { } refused)
        {
            return refused;
        }

        var query = new ArtistListQuery(CatalogueRequest.ScopeOf(context), await FollowedNamesAsync(context, follows).ConfigureAwait(false))
        {
            Text = q ?? "",
            Show = showNamed ?? ArtistShow.All,
            Sort = sortNamed ?? ArtistSort.Name,
            Offset = CatalogueRequest.OffsetOf(offset),
            Count = Paging.ClampCount(count),
        };
        return Results.Ok(await artists.GetListAsync(query, context.RequestAborted).ConfigureAwait(false));
    }

    private static async Task<IResult> FindAsync(
        string id,
        HttpContext context,
        ILibraryArtists artists,
        ILibraryMusicBrainz musicBrainz,
        IFollows follows)
    {
        var scope = CatalogueRequest.ScopeOf(context);
        var record = await artists
            .FindAsync(id, scope, await FollowedNamesAsync(context, follows).ConfigureAwait(false), context.RequestAborted)
            .ConfigureAwait(false);
        if (record is null)
        {
            return NoSuchArtist();
        }

        var facts = await musicBrainz.FindArtistFactsAsync(id, scope, context.RequestAborted).ConfigureAwait(false);
        return facts is null ? NoSuchArtist() : Results.Ok(new ArtistView(record.Entry, record.Albums, facts));
    }

    private static async Task<IResult> ReleasesAsync(
        string id,
        HttpContext context,
        ILibraryMusicBrainz musicBrainz,
        IWanted wanted)
    {
        var wantedByCaller = (await wanted.GetAsync(CatalogueRequest.AccountIdOf(context), context.RequestAborted).ConfigureAwait(false))
            .Albums
            .Select(album => new WantedRelease(album.Artist, album.Title))
            .ToList();
        var discography = await musicBrainz
            .FindDiscographyAsync(id, CatalogueRequest.ScopeOf(context), wantedByCaller, context.RequestAborted)
            .ConfigureAwait(false);
        return discography is null ? NoSuchArtist() : Results.Ok(discography);
    }

    private static async Task<IResult> BiographyAsync(
        string id,
        HttpContext context,
        ILibraryBiographies biographies,
        ILibraryMusicBrainz musicBrainz)
    {
        var scope = CatalogueRequest.ScopeOf(context);
        var biography = await biographies.FindAsync(id, scope, context.RequestAborted).ConfigureAwait(false);
        var facts = await musicBrainz.FindArtistFactsAsync(id, scope, context.RequestAborted).ConfigureAwait(false);
        return biography is null || facts is null
            ? NoSuchArtist()
            : Results.Ok(new BiographyView(biography.Text, biography.Source, facts));
    }

    private static async Task<IReadOnlyCollection<string>> FollowedNamesAsync(HttpContext context, IFollows follows) =>
        [.. (await follows.GetAsync(CatalogueRequest.AccountIdOf(context), context.RequestAborted).ConfigureAwait(false)).Select(follow => follow.Name)];

    private static IResult NoSuchArtist() => Problems.Refused(StatusCodes.Status404NotFound, "No such artist");
}
