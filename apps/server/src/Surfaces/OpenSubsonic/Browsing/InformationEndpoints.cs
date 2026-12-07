using Fonoteca.Library.Insights;
using Fonoteca.Library.Lists;
using Fonoteca.Listening.Plays;
using Fonoteca.OpenSubsonic.Annotation;
using Fonoteca.OpenSubsonic.Media;
using Fonoteca.OpenSubsonic.Protocol;
using Fonoteca.OpenSubsonic.Retrieval;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Fonoteca.OpenSubsonic.Browsing;

/// <summary>
/// The rest of the spec's Browsing category: artist and album info, similar songs and top songs.
/// <c>getArtistInfo</c> belongs to the folder views, so the similar artists it names are folders.
/// <c>getTopSongs</c> takes an artist's <c>id</c> or name, the id first, and lists the artist's songs
/// the caller has played most.
/// </summary>
public static class InformationEndpoints
{
    private const int DefaultSimilarArtists = 20;
    private const int DefaultSongs = 50;
    private const int MaximumCount = 500;
    private const int SmallImagePixels = 300;
    private const int MediumImagePixels = 600;
    private const int LargeImagePixels = 1200;

    // What the original server gives an artist it names but does not hold.
    private const string NotPresentId = "-1";

    public static void MapInformationEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapSubsonic("getArtistInfo", GetArtistInfoAsync);
        endpoints.MapSubsonic("getArtistInfo2", GetArtistInfo2Async);
        endpoints.MapSubsonic("getAlbumInfo", GetAlbumInfoAsync);
        endpoints.MapSubsonic("getAlbumInfo2", GetAlbumInfoAsync);
        endpoints.MapSubsonic("getSimilarSongs", call => GetSimilarSongsAsync(call, "similarSongs"));
        endpoints.MapSubsonic("getSimilarSongs2", call => GetSimilarSongsAsync(call, "similarSongs2"));
        endpoints.MapSubsonic("getTopSongs", GetTopSongsAsync);
    }

    private static async Task<SubsonicPayload?> GetArtistInfoAsync(SubsonicCall call)
    {
        var (insight, similar) = await FindArtistAsync(call, artist => artist.Folder is not null)
            .ConfigureAwait(false);
        var marks = await AccountMarks.ReadAsync(call).ConfigureAwait(false);
        return new("artistInfo", new ArtistInfo
        {
            Biography = insight.Biography,
            MusicBrainzId = insight.MusicBrainzId,
            LastFmUrl = insight.ExternalUrl,
            SmallImageUrl = ImageUrl(call, insight.CoverId, SmallImagePixels),
            MediumImageUrl = ImageUrl(call, insight.CoverId, MediumImagePixels),
            LargeImageUrl = ImageUrl(call, insight.CoverId, LargeImagePixels),
            SimilarArtist = similar
                .Select(artist => artist.Folder is { } folder
                    ? FolderMapping.ToArtist(folder, marks)
                    : new Artist { Id = NotPresentId, Name = artist.Name })
                .ToList(),
        });
    }

    private static async Task<SubsonicPayload?> GetArtistInfo2Async(SubsonicCall call)
    {
        var (insight, similar) = await FindArtistAsync(call, artist => artist.Artist is not null)
            .ConfigureAwait(false);
        var marks = await AccountMarks.ReadAsync(call).ConfigureAwait(false);
        return new("artistInfo2", new ArtistInfo2
        {
            Biography = insight.Biography,
            MusicBrainzId = insight.MusicBrainzId,
            LastFmUrl = insight.ExternalUrl,
            SmallImageUrl = ImageUrl(call, insight.CoverId, SmallImagePixels),
            MediumImageUrl = ImageUrl(call, insight.CoverId, MediumImagePixels),
            LargeImageUrl = ImageUrl(call, insight.CoverId, LargeImagePixels),
            SimilarArtist = similar
                .Select(artist => artist.Artist is { } held
                    ? CatalogueMapping.ToArtist(held, marks)
                    : new ArtistID3 { Id = NotPresentId, Name = artist.Name }.WithEverySupportedField())
                .ToList(),
        });
    }

    // Which similar artists a view holds differs; those it does not are listed only where asked for.
    private static async Task<(ArtistInsight Insight, IEnumerable<SimilarArtist> Similar)> FindArtistAsync(
        SubsonicCall call,
        Func<SimilarArtist, bool> isHeld)
    {
        var id = call.Parameters.Require("id");
        var query = new SimilarArtistQuery(
            call.Parameters.FindCount("count", DefaultSimilarArtists, MaximumCount),
            call.Parameters.FindFlag("includeNotPresent") ?? false,
            call.Scope);
        var insight = await Insights(call).FindArtistInsightAsync(id, query, call.CancellationToken)
            .ConfigureAwait(false)
            ?? throw SubsonicException.NotFound("Artist");
        return (insight, insight.SimilarArtists.Where(artist => query.IncludesNotPresent || isHeld(artist)));
    }

    private static async Task<SubsonicPayload?> GetAlbumInfoAsync(SubsonicCall call)
    {
        var id = call.Parameters.Require("id");
        var insight = await Insights(call).FindAlbumInsightAsync(id, call.Scope, call.CancellationToken)
            .ConfigureAwait(false)
            ?? throw SubsonicException.NotFound("Album");
        return new("albumInfo", new AlbumInfo
        {
            Notes = insight.Notes,
            MusicBrainzId = insight.MusicBrainzId,
            LastFmUrl = insight.ExternalUrl,
            SmallImageUrl = ImageUrl(call, insight.CoverId, SmallImagePixels),
            MediumImageUrl = ImageUrl(call, insight.CoverId, MediumImagePixels),
            LargeImageUrl = ImageUrl(call, insight.CoverId, LargeImagePixels),
        });
    }

    private static async Task<SubsonicPayload?> GetSimilarSongsAsync(SubsonicCall call, string element)
    {
        var id = call.Parameters.Require("id");
        var count = call.Parameters.FindCount("count", DefaultSongs, MaximumCount);
        var songs = await Insights(call).FindSimilarSongsAsync(id, count, call.Scope, call.CancellationToken)
            .ConfigureAwait(false)
            ?? throw SubsonicException.NotFound("Artist, album or song");
        var marks = await AccountMarks.ReadAsync(call).ConfigureAwait(false);
        return new(element, new Songs { Song = songs.Select(song => SongMapping.ToChild(song, marks)).ToList() });
    }

    private static async Task<SubsonicPayload?> GetTopSongsAsync(SubsonicCall call)
    {
        var id = call.Parameters.Find("id") is { Length: > 0 } given ? given : null;
        var name = id is null ? call.Parameters.Require("artist") : null;
        var count = call.Parameters.FindCount("count", DefaultSongs, MaximumCount);
        var lists = call.Services.GetRequiredService<ILibraryLists>();
        var artistSongIds = await (id is not null
                ? lists.GetSongIdsByArtistAsync(id, call.Scope, call.CancellationToken)
                : lists.GetSongIdsByArtistNameAsync(name!, call.Scope, call.CancellationToken))
            .ConfigureAwait(false);

        // The caller's own plays rank them: what the server's other listeners play is theirs.
        var tallies = await call.Services.GetRequiredService<IPlayHistory>()
            .GetTalliesAsync(call.Account, call.CancellationToken)
            .ConfigureAwait(false);
        var topIds = artistSongIds
            .Where(tallies.ContainsKey)
            .OrderByDescending(songId => tallies[songId].Count)
            .ThenByDescending(songId => tallies[songId].LastAt)
            .ThenBy(songId => songId, StringComparer.Ordinal)
            .Take(count)
            .ToList();
        var songs = await lists.FindSongsAsync(topIds, call.Scope, call.CancellationToken).ConfigureAwait(false);
        var marks = await AccountMarks.ReadAsync(call).ConfigureAwait(false);
        return new("topSongs", new Songs { Song = songs.Select(song => SongMapping.ToChild(song, marks)).ToList() });
    }

    private static string? ImageUrl(SubsonicCall call, string? coverId, int pixels) =>
        coverId is null ? null : CoverLinks.To(call, coverId, pixels);

    private static ILibraryInsights Insights(SubsonicCall call) =>
        call.Services.GetRequiredService<ILibraryInsights>();
}
