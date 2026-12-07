using Fonoteca.Insights;
using Fonoteca.Library.Browsing;
using Fonoteca.Library.Insights;
using Fonoteca.Library.Lists;

namespace Fonoteca.Host;

/// <summary>
/// Tells the library what other services say of its music: modules do not reference each other, so
/// this is where an id the library knows meets a MusicBrainz id the services know.
/// </summary>
internal sealed class InsightsFromOutside(
    ILibraryCatalogue catalogue,
    ILibraryFolders folders,
    ILibraryLists lists,
    ILibraryRecordings recordings,
    IOutsideFacts facts) : ILibraryInsights
{
    private const int MostSimilarArtistsSampled = 20;

    public async Task<ArtistInsight?> FindArtistInsightAsync(
        string id,
        SimilarArtistQuery query,
        CancellationToken cancellationToken)
    {
        var artist = await FindArtistAsync(id, query.Scope, cancellationToken).ConfigureAwait(false);
        if (artist is null)
        {
            return await IsHeldFolderAsync(id, query.Scope, cancellationToken).ConfigureAwait(false)
                ? new ArtistInsight()
                : null;
        }

        var known = artist.MusicBrainzId is null
            ? null
            : await facts.FindArtistAsync(artist.MusicBrainzId, cancellationToken).ConfigureAwait(false);
        var similar = known is null
            ? []
            : await NameSimilarAsync(known.Similar, query, cancellationToken).ConfigureAwait(false);
        return new ArtistInsight
        {
            Biography = known?.Biography,
            MusicBrainzId = artist.MusicBrainzId,
            ExternalUrl = known?.Url,
            SimilarArtists = similar,
        };
    }

    public async Task<AlbumInsight?> FindAlbumInsightAsync(string id, MusicScope scope, CancellationToken cancellationToken)
    {
        var album = (await catalogue.FindAlbumAsync(id, scope, cancellationToken).ConfigureAwait(false))?.Album;
        if (album is null
            && await catalogue.FindSongAsync(id, scope, cancellationToken).ConfigureAwait(false) is { AlbumId: { } albumId })
        {
            album = (await catalogue.FindAlbumAsync(albumId, scope, cancellationToken).ConfigureAwait(false))?.Album;
        }

        if (album is null)
        {
            // A client browsing folders asks about an album by its folder.
            return await IsHeldFolderAsync(id, scope, cancellationToken).ConfigureAwait(false) ? new AlbumInsight() : null;
        }

        var known = album.MusicBrainzId is null
            ? null
            : await facts.FindAlbumAsync(album.MusicBrainzId, cancellationToken).ConfigureAwait(false);
        return new AlbumInsight { Notes = known?.Notes, MusicBrainzId = album.MusicBrainzId, ExternalUrl = known?.Url };
    }

    public async Task<IReadOnlyList<Song>?> FindSimilarSongsAsync(
        string id,
        int count,
        MusicScope scope,
        CancellationToken cancellationToken)
    {
        var artist = await FindArtistAsync(id, scope, cancellationToken).ConfigureAwait(false);
        if (artist is null)
        {
            return await IsHeldFolderAsync(id, scope, cancellationToken).ConfigureAwait(false) ? [] : null;
        }

        var known = artist.MusicBrainzId is null
            ? null
            : await facts.FindArtistAsync(artist.MusicBrainzId, cancellationToken).ConfigureAwait(false);
        var heldSimilar = known is null
            ? []
            : await NameSimilarAsync(known.Similar, new SimilarArtistQuery(MostSimilarArtistsSampled, false, scope), cancellationToken)
                .ConfigureAwait(false);

        var songIds = new List<string>();
        foreach (var held in heldSimilar.Select(similar => similar.Artist!.Id).Prepend(artist.Id))
        {
            songIds.AddRange(await lists.GetSongIdsByArtistAsync(held, scope, cancellationToken).ConfigureAwait(false));
        }

        var picked = songIds.Distinct().ToArray();
        Random.Shared.Shuffle(picked);
        return await lists.FindSongsAsync(picked.Take(count).ToList(), scope, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The artist an id stands for, or whose album or song it stands for.</summary>
    private async Task<ArtistSummary?> FindArtistAsync(string id, MusicScope scope, CancellationToken cancellationToken)
    {
        if ((await catalogue.FindArtistAsync(id, scope, cancellationToken).ConfigureAwait(false))?.Artist is { } artist)
        {
            return artist;
        }

        var billedId = (await catalogue.FindAlbumAsync(id, scope, cancellationToken).ConfigureAwait(false))?.Album.ArtistId
            ?? (await catalogue.FindSongAsync(id, scope, cancellationToken).ConfigureAwait(false))?.ArtistId;
        return billedId is null
            ? null
            : (await catalogue.FindArtistAsync(billedId, scope, cancellationToken).ConfigureAwait(false))?.Artist;
    }

    private async Task<bool> IsHeldFolderAsync(string id, MusicScope scope, CancellationToken cancellationToken) =>
        await folders.FindFolderAsync(id, scope, cancellationToken).ConfigureAwait(false) is not null;

    /// <summary>
    /// The similar artists, those the library holds named by their artist. Those it does not hold go
    /// last, and only where they are asked for.
    /// </summary>
    private async Task<IReadOnlyList<SimilarArtist>> NameSimilarAsync(
        IReadOnlyList<SimilarArtistFact> similar,
        SimilarArtistQuery query,
        CancellationToken cancellationToken)
    {
        var artistIds = await recordings.FindArtistIdsAsync(similar.Select(fact => fact.MusicBrainzId).ToList(), cancellationToken)
            .ConfigureAwait(false);
        var held = (await lists.FindArtistsAsync([.. artistIds.Values], query.Scope, cancellationToken).ConfigureAwait(false))
            .ToDictionary(artist => artist.Id);
        var named = similar
            .Select(fact => new SimilarArtist(fact.Name)
            {
                Artist = artistIds.TryGetValue(fact.MusicBrainzId, out var artistId) ? held.GetValueOrDefault(artistId) : null,
            })
            .ToList();
        return named
            .Where(artist => artist.Artist is not null)
            .Concat(query.IncludesNotPresent ? named.Where(artist => artist.Artist is null) : [])
            .Take(query.Count)
            .ToList();
    }
}
