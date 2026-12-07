using Fonoteca.Insights;
using Fonoteca.Library.Browsing;
using Fonoteca.Library.Insights;
using Fonoteca.Library.Lists;
using Fonoteca.Library.Similarity;
using Fonoteca.Similarity;

namespace Fonoteca.Host;

/// <summary>
/// Tells the library what other services say of its music: modules do not reference each other, so
/// this is where an id the library knows meets a MusicBrainz id the services know. Similar artists
/// and songs are not from a service but from how the music sounds: the songs nearest the middle of
/// an artist's own.
/// </summary>
internal sealed class InsightsFromOutside(
    ILibraryCatalogue catalogue,
    ILibraryFolders folders,
    ILibraryLists lists,
    ISonicVectors vectors,
    ILibraryAudio audio,
    IOutsideFacts facts) : ILibraryInsights
{
    // The songs whose artists name the similar ones: enough that several artists show up.
    private const int SongsSampledForArtists = 300;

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
        var similar = await SimilarArtistsAsync(artist, query.Count, query.Scope, cancellationToken).ConfigureAwait(false);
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

        var near = await NearestToArtistAsync(artist, count, leavingOut: false, scope, cancellationToken).ConfigureAwait(false);
        return await SongsInOrderAsync(near, scope, cancellationToken).ConfigureAwait(false);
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

    private async Task<IReadOnlyList<SimilarArtist>> SimilarArtistsAsync(
        ArtistSummary artist,
        int count,
        MusicScope scope,
        CancellationToken cancellationToken)
    {
        var near = await NearestToArtistAsync(artist, SongsSampledForArtists, leavingOut: true, scope, cancellationToken)
            .ConfigureAwait(false);
        var songs = (await SongsInOrderAsync(near, scope, cancellationToken).ConfigureAwait(false))
            .ToDictionary(song => song.Id);

        // An artist weighs what their songs among the nearest add up to.
        var weights = near
            .Where(neighbour => songs.TryGetValue(neighbour.SongId, out var song) && song.ArtistId is not null && song.ArtistId != artist.Id)
            .GroupBy(neighbour => songs[neighbour.SongId].ArtistId!)
            .OrderByDescending(group => group.Sum(neighbour => neighbour.Similarity))
            .Take(count)
            .Select(group => group.Key)
            .ToList();
        var held = (await lists.FindArtistsAsync(weights, scope, cancellationToken).ConfigureAwait(false))
            .ToDictionary(found => found.Id);

        // A folder client sees an artist as the folder of that name directly in a music root.
        var rootFolders = (await folders.GetRootContentsAsync(scope, cancellationToken).ConfigureAwait(false)).Folders
            .GroupBy(folder => folder.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.CurrentCultureIgnoreCase);
        return weights
            .Where(held.ContainsKey)
            .Select(id => new SimilarArtist(held[id].Name)
            {
                Artist = held[id],
                Folder = rootFolders.GetValueOrDefault(held[id].Name),
            })
            .ToList();
    }

    private async Task<IReadOnlyList<Neighbour>> NearestToArtistAsync(
        ArtistSummary artist,
        int count,
        bool leavingOut,
        MusicScope scope,
        CancellationToken cancellationToken)
    {
        var songIds = await lists.GetSongIdsByArtistAsync(artist.Id, scope, cancellationToken).ConfigureAwait(false);
        var among = scope.RootIds is null ? null : await audio.GetSongIdsAsync(scope, cancellationToken).ConfigureAwait(false);
        return await vectors.NearestToMiddleAsync([.. songIds], count, among, leavingOut, cancellationToken).ConfigureAwait(false);
    }

    private async Task<IReadOnlyList<Song>> SongsInOrderAsync(
        IReadOnlyList<Neighbour> near,
        MusicScope scope,
        CancellationToken cancellationToken)
    {
        var songs = (await lists.FindSongsAsync(near.Select(neighbour => neighbour.SongId).ToList(), scope, cancellationToken)
            .ConfigureAwait(false)).ToDictionary(song => song.Id);
        return near.Where(neighbour => songs.ContainsKey(neighbour.SongId)).Select(neighbour => songs[neighbour.SongId]).ToList();
    }
}
