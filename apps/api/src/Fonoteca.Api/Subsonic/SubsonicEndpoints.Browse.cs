using System.Net;
using Fonoteca.Api.Endpoints;
using Fonoteca.Api.Library;
using Fonoteca.Data;
using Fonoteca.Domain.Catalogue;
using Microsoft.EntityFrameworkCore;

namespace Fonoteca.Api.Subsonic;

/// <summary>
/// Browsing what the catalogue knows: artists, albums and the songs on them.
/// </summary>
/// <remarks>
/// The id3 half of the protocol. An album is a <see cref="ReleaseGroup"/>, as
/// everywhere else here: a pressing is claimed only on proof, so most albums
/// have none, and a song's numbers are the pressing's where one is claimed and
/// the file's own tags otherwise.
///
/// <b>Only albums the library actually holds files for appear.</b> An album
/// the catalogue knows about but owns nothing of is a gap on the Acquire screen,
/// not an album a client should offer to play.
///
/// <b>The album's own answers are what the web client shows.</b> The billing
/// line is <c>CreditLine</c> over the credits in position order, and a person's
/// corrections are applied through <c>PersonEdits</c> — so an album somebody
/// retitled by hand is retitled here too, rather than reverting to what
/// MusicBrainz said on a phone.
/// </remarks>
public static partial class SubsonicEndpoints
{
    /// <summary>How many albums a list answers with when the client does not say.</summary>
    private const int DefaultListSize = 10;

    /// <summary>The protocol's own ceiling on a list.</summary>
    private const int MaxListSize = 500;

    /// <summary>
    /// What an alphabetical index ignores at the front of a name.
    /// </summary>
    /// <remarks>
    /// Advertised rather than applied: the catalogue already holds
    /// <c>Artist.SortName</c>, which is MusicBrainz's own answer — "Beatles,
    /// The" — and is a better one than any article list. This is on the wire so
    /// a client knows not to apply its own.
    /// </remarks>
    private const string IgnoredArticles = "The El La Los Las Le Les";

    /// <summary>Where every genre's description comes from, as getGenres credits it.</summary>
    private const string GenreDescriptionSource = "Wikipedia";

    private static async Task<IResult> GetArtists(
        FonotecaDbContext db,
        CancellationToken cancellationToken)
    {
        var albums = await AlbumsAsync(db, artist: null, cancellationToken).ConfigureAwait(false);
        var artists = await ArtistsOfAsync(db, albums, cancellationToken).ConfigureAwait(false);

        var indexed = artists
            .GroupBy(artist => Initial(artist.SortName ?? artist.Name))
            .OrderBy(bucket => bucket.Key, StringComparer.Ordinal)
            .ToList();

        return SubsonicResult.Ok("artists", root =>
        {
            root.Attr("ignoredArticles", IgnoredArticles);

            root.Children("index", indexed, (index, bucket) =>
            {
                index.Attr("name", bucket.Key);
                index.Children("artist", bucket, WriteArtist);
            });
        });
    }

    private static async Task<IResult> GetArtist(
        HttpContext http,
        FonotecaDbContext db,
        CancellationToken cancellationToken)
    {
        if (SubsonicIds.AsArtist(Text(http, "id")) is not { } artistId)
        {
            return SubsonicResult.Error(70, "No such artist.");
        }

        var albums = await AlbumsAsync(db, artistId, cancellationToken).ConfigureAwait(false);

        // Any artist the catalogue holds, billed on an album or not: a song's
        // artists and a loved composer carry ids a client opens here too.
        var artist = (await ArtistsOfAsync(db, albums, cancellationToken, [artistId]).ConfigureAwait(false))
            .FirstOrDefault(row => row.Id == artistId);

        if (artist is null) return SubsonicResult.Error(70, "No such artist.");

        // The albums listed, not only the ones billed to them.
        artist = artist with { AlbumCount = albums.Count };

        return SubsonicResult.Ok("artist", root =>
        {
            WriteArtist(root, artist);
            root.Children("album", albums, WriteAlbum);
        });
    }

    private static async Task<IResult> GetAlbum(
        HttpContext http,
        FonotecaDbContext db,
        CancellationToken cancellationToken)
    {
        if (SubsonicIds.AsAlbum(Text(http, "id")) is not { } albumId)
        {
            return SubsonicResult.Error(70, "No such album.");
        }

        var albums = await AlbumsAsync(db, artist: null, cancellationToken, albumId)
            .ConfigureAwait(false);

        if (albums.Count == 0) return SubsonicResult.Error(70, "No such album.");

        var album = albums[0];
        var songs = await SongsAsync(db, albumId, cancellationToken).ConfigureAwait(false);

        return SubsonicResult.Ok("album", root =>
        {
            WriteAlbum(root, album);
            root.Children("song", songs, WriteSong);
        });
    }

    /// <summary>
    /// What is known about an artist: their biography and MusicBrainz id.
    /// </summary>
    /// <remarks>
    /// <b>The biography is the lead of their English Wikipedia article</b>,
    /// sent as HTML ending in a link to it, as Last.fm's are: it is somebody
    /// else's prose under CC BY-SA and never travels without its credit.
    ///
    /// <b>Similar artists are the ones that sound nearest</b> (<c>count</c>,
    /// default 20): the artists whose centroid of song vectors is closest to
    /// this one's (ADR 0022), none until the analyse pass has listened. No
    /// service is asked. <b>No images or Last.fm address</b>: the picture is the
    /// artist's <c>coverArt</c>, which a client fetches through
    /// <c>getCoverArt</c>.
    /// </remarks>
    private static Task<IResult> GetArtistInfo2(
        HttpContext http,
        FonotecaDbContext db,
        CancellationToken cancellationToken) =>
        ArtistInfoAsync("artistInfo2", SubsonicIds.AsArtist(Text(http, "id")), SimilarArtistCount(http), db, cancellationToken);

    /// <summary>
    /// The older form of <see cref="GetArtistInfo2"/>: the same answer under
    /// <c>artistInfo</c>, for an artist, an album or a song id — an album's or
    /// a song's artist being the one billed on it.
    /// </summary>
    private static async Task<IResult> GetArtistInfo(
        HttpContext http,
        FonotecaDbContext db,
        CancellationToken cancellationToken)
    {
        var id = Text(http, "id");
        var artistId = SubsonicIds.AsArtist(id);

        if (artistId is null && SubsonicIds.AsAlbum(id) is { } albumId)
        {
            var albums = await AlbumsAsync(db, artist: null, cancellationToken, albumId).ConfigureAwait(false);
            artistId = albums.Count > 0 ? albums[0].ArtistId : null;
        }
        else if (artistId is null && SubsonicIds.AsSong(id) is { } fileId)
        {
            var songs = await SongsAsync(db, album: null, cancellationToken, fileId).ConfigureAwait(false);
            artistId = songs.Count > 0 ? songs[0].ArtistId : null;
        }

        return await ArtistInfoAsync("artistInfo", artistId, SimilarArtistCount(http), db, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<IResult> ArtistInfoAsync(
        string rootName,
        ArtistId? requested,
        int similarCount,
        FonotecaDbContext db,
        CancellationToken cancellationToken)
    {
        if (requested is not { } artistId)
        {
            return SubsonicResult.Error(70, "No such artist.");
        }

        var artist = await db.Artists
            .AsNoTracking()
            .Where(row => row.Id == artistId)
            .Select(row => new { row.BiographyText, row.BiographyUrl, row.Mbid })
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        if (artist is null) return SubsonicResult.Error(70, "No such artist.");

        var similar = await SimilarArtistsAsync(db, artistId, similarCount, cancellationToken).ConfigureAwait(false);

        return SubsonicResult.Ok(rootName, root =>
        {
            root.Text("biography", Credited(artist.BiographyText, artist.BiographyUrl));
            root.Text("musicBrainzId", artist.Mbid?.ToString());
            root.Children("similarArtist", similar, WriteArtist);
        });
    }

    private static int SimilarArtistCount(HttpContext http) =>
        Number(http, "count", DefaultSimilarArtistsCount, MaxListSize);

    /// <summary>
    /// What is known about an album: its notes and MusicBrainz id.
    /// </summary>
    /// <remarks>
    /// The notes are the lead of the album's English Wikipedia article,
    /// credited as an artist's biography is. The protocol also takes a song's
    /// id here, for the album it is on.
    /// </remarks>
    private static async Task<IResult> GetAlbumInfo2(
        HttpContext http,
        FonotecaDbContext db,
        CancellationToken cancellationToken)
    {
        var id = Text(http, "id");
        var albumId = SubsonicIds.AsAlbum(id);

        if (albumId is null && SubsonicIds.AsSong(id) is { } fileId)
        {
            var songs = await SongsAsync(db, album: null, cancellationToken, fileId).ConfigureAwait(false);
            albumId = songs.Count > 0 ? songs[0].AlbumId : null;
        }

        var album = albumId is not { } group
            ? null
            : await db.ReleaseGroups
                .AsNoTracking()
                .Where(row => row.Id == group)
                .Select(row => new { row.ReviewText, row.ReviewUrl, row.Mbid })
                .FirstOrDefaultAsync(cancellationToken)
                .ConfigureAwait(false);

        if (album is null) return SubsonicResult.Error(70, "No such album.");

        return SubsonicResult.Ok("albumInfo", root =>
        {
            root.Text("notes", Credited(album.ReviewText, album.ReviewUrl));
            root.Text("musicBrainzId", album.Mbid?.ToString());
        });
    }

    /// <summary>
    /// An artist's most played songs: none, on purpose.
    /// </summary>
    /// <remarks>
    /// Popularity is a question about listening, here or anywhere, and nothing
    /// here records a play or asks a service that does — so the honest answer
    /// is an empty list, as <c>frequent</c> is, not a missing method.
    /// </remarks>
    private static IResult GetTopSongs() =>
        SubsonicResult.Ok("topSongs", root => root.Children("song", Array.Empty<Song>(), WriteSong));

    /// <summary>
    /// An article's plain text as HTML, its paragraphs kept, followed by a
    /// link to where it came from; nothing without both.
    /// </summary>
    private static string? Credited(string? text, string? url) =>
        string.IsNullOrWhiteSpace(text) || string.IsNullOrWhiteSpace(url)
            ? null
            : $"{WebUtility.HtmlEncode(text.Trim()).ReplaceLineEndings("<br/>")}<br/><br/><a href=\"{WebUtility.HtmlEncode(url)}\">Read more on {EnrichmentService.BiographySource(url)}</a>";

    /// <summary>
    /// A shelf of albums.
    /// </summary>
    /// <remarks>
    /// <c>frequent</c> and <c>recent</c> are the signed-in listener's albums
    /// played, most played and last played first (<see cref="Listening.PlayCounts"/>);
    /// an album never played is on neither. <c>starred</c> is the loved
    /// albums, newest love first.
    /// </remarks>
    private static async Task<IResult> GetAlbumList2(
        HttpContext http,
        FonotecaDbContext db,
        CancellationToken cancellationToken)
    {
        var page = await AlbumListAsync(http, db, cancellationToken).ConfigureAwait(false);

        return SubsonicResult.Ok(
            "albumList2",
            list => list.Children("album", page, WriteAlbum));
    }

    /// <summary>
    /// The older form of <see cref="GetAlbumList2"/>: the same shelves, with
    /// each album a directory a client opens through <c>getMusicDirectory</c>.
    /// </summary>
    private static async Task<IResult> GetAlbumList(
        HttpContext http,
        FonotecaDbContext db,
        CancellationToken cancellationToken)
    {
        var page = await AlbumListAsync(http, db, cancellationToken).ConfigureAwait(false);

        return SubsonicResult.Ok(
            "albumList",
            list => list.Children("album", page, WriteAlbumAsDirectory));
    }

    private static async Task<List<Album>> AlbumListAsync(
        HttpContext http,
        FonotecaDbContext db,
        CancellationToken cancellationToken)
    {
        var type = Text(http, "type") ?? "alphabeticalByName";
        var size = Number(http, "size", DefaultListSize, MaxListSize);
        var offset = Number(http, "offset", 0, int.MaxValue);

        var albums = await AlbumsAsync(db, artist: null, cancellationToken).ConfigureAwait(false);

        IEnumerable<Album> ordered = type switch
        {
            "alphabeticalByArtist" => albums
                .OrderBy(album => album.Artist ?? string.Empty, StringComparer.OrdinalIgnoreCase)
                .ThenBy(album => album.Name, StringComparer.OrdinalIgnoreCase),

            // Newest by when the library gained it, which is what the album list
            // sorts "added" by: the media file ids are UUIDv7 and time-ordered,
            // so the largest one under an album is when its first file arrived.
            "newest" => albums.OrderByDescending(album => album.Added),

            "byYear" => ByYear(http, albums),

            "byGenre" => Text(http, "genre") is { } genre
                ? albums
                    .Where(album => album.Genres.Contains(genre, StringComparer.OrdinalIgnoreCase))
                    .OrderBy(album => album.Name, StringComparer.OrdinalIgnoreCase)
                : [],

            "random" => albums.OrderBy(_ => Random.Shared.Next()),

            "starred" => albums.Where(album => album.Starred is not null).OrderByDescending(album => album.Starred),

            "frequent" => albums
                .Where(album => album.PlayCount > 0)
                .OrderByDescending(album => album.PlayCount)
                .ThenByDescending(album => album.Played),

            // The account's own stars, best first; unrated albums are not on it.
            "highest" => albums
                .Where(album => album.UserRating is not null)
                .OrderByDescending(album => album.UserRating)
                .ThenBy(album => album.Name, StringComparer.OrdinalIgnoreCase),

            "recent" => albums.Where(album => album.Played is not null).OrderByDescending(album => album.Played),

            _ => albums.OrderBy(album => album.Name, StringComparer.OrdinalIgnoreCase),
        };

        return ordered.Skip(offset).Take(size).ToList();
    }

    /// <summary>
    /// Every genre a file here carries, with how many songs and albums carry it
    /// and the genres it sits under.
    /// </summary>
    /// <remarks>
    /// Counted by the rule the tag write uses (<see cref="FileGenres"/>), over a
    /// projection of two short columns per file rather than the whole song —
    /// the songs are the many. <c>parents</c> is <see cref="Genres.TopsOf"/>,
    /// Fonoteca's <c>fonotecaGenres</c>: left out for a top and for
    /// <see cref="Genres.Other"/>, both tops for a fusion. A genre carried is
    /// carried with its tops, so each parent is in the list too.
    /// <c>description</c> is the lead of the Wikipedia article
    /// <see cref="GenreArticles"/> names for it, with <c>descriptionSource</c>
    /// and the article as <c>descriptionUrl</c> to credit; left out where there
    /// is none, or it was read from an article no longer named.
    /// </remarks>
    private static async Task<IResult> GetGenres(
        FonotecaDbContext db,
        CancellationToken cancellationToken)
    {
        var files = await db.MediaFiles
            .AsNoTracking()
            .Select(file => new
            {
                Album = file.ReleaseGroup != null ? file.ReleaseGroup.Genres : null,
                Recording = file.Recording != null ? file.Recording.Genres : null,
            })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var albums = await AlbumsAsync(db, artist: null, cancellationToken).ConfigureAwait(false);

        var songCounts = files
            .SelectMany(file => FileGenres.Of(file.Album, file.Recording))
            .CountBy(genre => genre, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(StringComparer.OrdinalIgnoreCase);

        var albumCounts = albums
            .SelectMany(album => album.Genres)
            .CountBy(genre => genre, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(StringComparer.OrdinalIgnoreCase);

        var genres = songCounts.Keys
            .Union(albumCounts.Keys, StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var descriptions = (await db.GenreDescriptions
                .AsNoTracking()
                .Where(description => description.Text != null)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false))
            .Where(GenreArticles.IsCurrent)
            .ToDictionary(description => description.Genre, StringComparer.OrdinalIgnoreCase);

        return SubsonicResult.Ok(
            "genres",
            list => list.Children("genre", genres, (writer, genre) =>
            {
                writer.Attr("songCount", songCounts.GetValueOrDefault(genre));
                writer.Attr("albumCount", albumCounts.GetValueOrDefault(genre));

                if (Genres.TopsOf(genre) is { Count: > 0 } parents) writer.StringsAttr("parents", parents);

                if (descriptions.GetValueOrDefault(genre) is { } description)
                {
                    writer.Attr("description", description.Text);
                    writer.Attr("descriptionSource", GenreDescriptionSource);
                    writer.Attr("descriptionUrl", description.Url);
                }

                writer.Value(genre);
            }));
    }

    /// <summary>
    /// The songs carrying one genre, a page at a time.
    /// </summary>
    /// <remarks>
    /// SQL narrows the files to those stating a name that carries the genre
    /// (<see cref="Genres.Stating"/>), since the catalogue stores MusicBrainz's
    /// names and a client asks for Fonoteca's, and <see cref="FileGenres"/>
    /// decides in memory, because only the first five stated count. ponytail:
    /// the page is cut after the filter, so a broad genre loads every file
    /// carrying it once per page; a genre table is the upgrade if a client
    /// pages deep.
    /// </remarks>
    private static async Task<IResult> GetSongsByGenre(
        HttpContext http,
        FonotecaDbContext db,
        CancellationToken cancellationToken)
    {
        if (Text(http, "genre") is not { } genre)
        {
            return SubsonicResult.Error(10, "Required parameter is missing: genre.");
        }

        var count = Number(http, "count", DefaultListSize, MaxListSize);
        var offset = Number(http, "offset", 0, int.MaxValue);
        var stated = await CatalogueEndpoints.StatedGenresAsync(db, cancellationToken).ConfigureAwait(false);
        var patterns = Genres
            .Stating(stated, carried => carried.Equals(genre, StringComparison.OrdinalIgnoreCase))
            .Select(name => $"%, {Escape(name)}, %")
            .ToArray();

        var candidates = db.MediaFiles.AsNoTracking().Where(file =>
            (file.ReleaseGroup != null && patterns.Any(pattern => EF.Functions.ILike(", " + file.ReleaseGroup.Genres + ", ", pattern)))
            || (file.Recording != null && patterns.Any(pattern => EF.Functions.ILike(", " + file.Recording.Genres + ", ", pattern))));

        var songs = await SongsAsync(db, candidates, cancellationToken).ConfigureAwait(false);

        var page = songs
            .Where(song => song.Genres.Contains(genre, StringComparer.OrdinalIgnoreCase))
            .Skip(offset)
            .Take(count)
            .ToList();

        return SubsonicResult.Ok(
            "songsByGenre",
            list => list.Children("song", page, WriteSong));
    }

    private static async Task<IResult> GetSong(
        HttpContext http,
        FonotecaDbContext db,
        CancellationToken cancellationToken)
    {
        if (SubsonicIds.AsSong(Text(http, "id")) is not { } fileId)
        {
            return SubsonicResult.Error(70, "No such song.");
        }

        var songs = await SongsAsync(db, album: null, cancellationToken, fileId)
            .ConfigureAwait(false);

        return songs.Count == 0
            ? SubsonicResult.Error(70, "No such song.")
            : SubsonicResult.Ok("song", song => WriteSong(song, songs[0]));
    }

    /// <summary>
    /// Search, over the catalogue.
    /// </summary>
    /// <remarks>
    /// The note elsewhere that search needs a Solr index is about searching
    /// <i>MusicBrainz</i>, behind the by-hand album screen; searching what is
    /// already here owes a mirror nothing.
    ///
    /// <b>Songs are matched in SQL and artists and albums in memory</b>, which
    /// is not an oversight but is worth knowing: the files are the many, so they
    /// go through <c>ILIKE</c> and the trigram indexes, while the album list is
    /// already loaded whole for every other shelf on this surface and filtering
    /// it again costs nothing. The day the album list stops being loaded whole,
    /// this is the second place to change.
    ///
    /// An empty query means everything, because several clients open their
    /// search screen by asking for it.
    /// </remarks>
    private static async Task<IResult> Search3(
        HttpContext http,
        FonotecaDbContext db,
        CancellationToken cancellationToken)
    {
        var (artists, albums, songs) = await SearchAsync(http, db, cancellationToken).ConfigureAwait(false);

        return SubsonicResult.Ok("searchResult3", result =>
        {
            result.Children("artist", artists, WriteArtist);
            result.Children("album", albums, WriteAlbum);
            result.Children("song", songs, WriteSong);
        });
    }

    /// <summary>The older form of <see cref="Search3"/>, its albums directories.</summary>
    private static async Task<IResult> Search2(
        HttpContext http,
        FonotecaDbContext db,
        CancellationToken cancellationToken)
    {
        var (artists, albums, songs) = await SearchAsync(http, db, cancellationToken).ConfigureAwait(false);

        return SubsonicResult.Ok("searchResult2", result =>
        {
            result.Children("artist", artists, WriteArtist);
            result.Children("album", albums, WriteAlbumAsDirectory);
            result.Children("song", songs, WriteSong);
        });
    }

    private static async Task<(List<SubsonicArtist> Artists, List<Album> Albums, IReadOnlyList<Song> Songs)> SearchAsync(
        HttpContext http,
        FonotecaDbContext db,
        CancellationToken cancellationToken)
    {
        var query = Text(http, "query")?.Trim();
        var wanted = query is null or "" or "\"\"" ? null : $"%{Escape(query)}%";

        var artistCount = Number(http, "artistCount", 20, MaxListSize);
        var albumCount = Number(http, "albumCount", 20, MaxListSize);
        var songCount = Number(http, "songCount", 20, MaxListSize);

        var albums = await AlbumsAsync(db, artist: null, cancellationToken).ConfigureAwait(false);
        var artists = await ArtistsOfAsync(db, albums, cancellationToken).ConfigureAwait(false);

        var matchingArtists = artists
            .Where(artist => wanted is null || Matches(artist.Name, query))
            .Skip(Number(http, "artistOffset", 0, int.MaxValue))
            .Take(artistCount)
            .ToList();

        var matchingAlbums = albums
            .Where(album => wanted is null
                || Matches(album.Name, query)
                || Matches(album.Artist, query))
            .Skip(Number(http, "albumOffset", 0, int.MaxValue))
            .Take(albumCount)
            .ToList();

        var songs = await SearchSongsAsync(
                db,
                wanted,
                Number(http, "songOffset", 0, int.MaxValue),
                songCount,
                cancellationToken)
            .ConfigureAwait(false);

        return (matchingArtists, matchingAlbums, songs);
    }

    private static IEnumerable<Album> ByYear(HttpContext http, IReadOnlyList<Album> albums)
    {
        var from = Number(http, "fromYear", 0, int.MaxValue);
        var to = Number(http, "toYear", int.MaxValue, int.MaxValue);

        // The protocol allows the range backwards, and means reverse order by it.
        var (low, high) = from <= to ? (from, to) : (to, from);

        var within = albums.Where(album => album.Year is { } year && year >= low && year <= high);

        return from <= to
            ? within.OrderBy(album => album.Year)
            : within.OrderByDescending(album => album.Year);
    }

    private static bool Matches(string? value, string? query) =>
        value is not null
        && query is not null
        && value.Contains(query, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The first letter a name files under.
    /// </summary>
    /// <remarks>
    /// Anything that is not a letter goes under <c>#</c>, which is where every
    /// client's index puts numerals and every alphabet it does not have a row
    /// for. The sort name is used where there is one, so "The Beatles" files
    /// under B because MusicBrainz says "Beatles, The" — not because of an
    /// article list.
    /// </remarks>
    private static string Initial(string name)
    {
        var trimmed = name.TrimStart();

        return trimmed.Length > 0 && char.IsLetter(trimmed[0])
            ? char.ToUpperInvariant(trimmed[0]).ToString()
            : "#";
    }

    private static string Escape(string value) =>
        value.Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("%", "\\%", StringComparison.Ordinal)
            .Replace("_", "\\_", StringComparison.Ordinal);

    private static void WriteArtist(ISubsonicWriter writer, SubsonicArtist artist)
    {
        writer.Attr("id", SubsonicIds.Artist(artist.Id));
        writer.Attr("name", artist.Name);
        writer.Attr("albumCount", artist.AlbumCount);
        writer.Attr("sortName", artist.SortName);
        writer.Attr("musicBrainzId", artist.Mbid?.Value.ToString());

        // The artist page's picture, served by getCoverArt so a client never
        // contacts a CDN; absent where there is none, and the client draws its
        // placeholder. `artistImageUrl` stays for clients that read only that.
        writer.Attr("coverArt", artist.Pictured ? SubsonicIds.Artist(artist.Id) : null);
        writer.Attr("artistImageUrl", artist.Portrait);

        // The wide picture behind the artist page (`fonotecaArtistBanner`),
        // served by getCoverArt the same way.
        writer.Attr("bannerArt", artist.Bannered ? SubsonicIds.Banner(artist.Id) : null);
        writer.Attr("starred", artist.Starred);
        writer.Attr("userRating", artist.UserRating);
    }

    /// <summary>
    /// An album as the older protocol's directory: <c>parent</c> is its artist,
    /// which <c>getMusicDirectory</c> opens.
    /// </summary>
    private static void WriteAlbumAsDirectory(ISubsonicWriter writer, Album album)
    {
        writer.Attr("parent", album.ArtistId is { } artist ? SubsonicIds.Artist(artist) : null);
        WriteAlbum(writer, album);
    }

    private static void WriteAlbum(ISubsonicWriter writer, Album album)
    {
        writer.Attr("id", SubsonicIds.Album(album.Id));
        writer.Attr("name", album.Name);

        // `album` and `title` beside `name`, because the three generations of
        // this protocol disagree about which one an album's title lives in and
        // clients read whichever they were written against.
        writer.Attr("album", album.Name);
        writer.Attr("title", album.Name);
        writer.Attr("artist", album.Artist);
        writer.Attr("artistId", album.ArtistId is { } id ? SubsonicIds.Artist(id) : null);
        writer.Attr("coverArt", SubsonicIds.Album(album.Id));
        writer.Attr("songCount", album.SongCount);
        writer.Attr("duration", album.Duration);
        writer.Attr("created", album.Created);
        writer.Attr("starred", album.Starred);
        writer.Attr("userRating", album.UserRating);
        writer.Attr("playCount", album.PlayCount);
        writer.Attr("played", album.Played);
        writer.Attr("year", album.Year);
        writer.Attr("genre", album.Genres.Count > 0 ? album.Genres[0] : null);
        writer.Attr("musicBrainzId", album.Mbid?.Value.ToString());
        writer.Attr("isDir", true);
        writer.Attr("isCompilation", album.IsCompilation);

        // OpenSubsonic's, as a song's: each artist the album is billed to,
        // once, named as getArtist names them.
        writer.Children<(ArtistId Id, string Name)>("artists", album.Artists, static (artists, artist) =>
        {
            artists.Attr("id", SubsonicIds.Artist(artist.Id));
            artists.Attr("name", artist.Name);
        });
        writer.Children("genres", album.Genres, WriteGenre);
        writer.Strings("releaseTypes", album.ReleaseTypes);
    }

    /// <summary>OpenSubsonic's list beside the protocol's single <c>genre</c>, which keeps the first.</summary>
    private static void WriteGenre(ISubsonicWriter writer, string genre) => writer.Attr("name", genre);

    private static void WriteSong(ISubsonicWriter writer, Song song) =>
        WriteSong(writer, song, parent: null);

    /// <param name="parent">
    /// What a client walks up to. Null means the album, which is right when the
    /// song was reached through one; folder browsing passes the directory it
    /// listed instead.
    /// </param>
    private static void WriteSong(ISubsonicWriter writer, Song song, string? parent)
    {
        writer.Attr("id", song.Id);
        writer.Attr(
            "parent",
            parent ?? (song.AlbumId is { } album ? SubsonicIds.Album(album) : null));
        writer.Attr("isDir", false);
        writer.Attr("title", song.Title);
        writer.Attr("album", song.Album);
        writer.Attr("artist", song.Artist);
        writer.Attr("track", song.Track);
        writer.Attr("discNumber", song.DiscNumber);
        writer.Attr("year", song.Year);
        writer.Attr("coverArt", song.AlbumId is { } cover ? SubsonicIds.Album(cover) : song.Id);
        writer.Attr("size", song.SizeBytes);
        writer.Attr("contentType", song.ContentType);
        writer.Attr("suffix", song.Suffix);
        writer.Attr("duration", song.DurationSeconds);
        writer.Attr("bitRate", song.BitRateKbps);
        writer.Attr("samplingRate", song.SampleRateHz);
        writer.Attr("channelCount", song.Channels);
        writer.Attr("bitDepth", song.BitDepth);
        writer.Attr("path", song.Path);
        writer.Attr("albumId", song.AlbumId is { } owner ? SubsonicIds.Album(owner) : null);
        writer.Attr("artistId", song.ArtistId is { } billed ? SubsonicIds.Artist(billed) : null);
        writer.Attr("created", song.Created);
        writer.Attr("starred", song.Starred);
        writer.Attr("userRating", song.UserRating);
        writer.Attr("playCount", song.PlayCount);
        writer.Attr("played", song.Played);
        writer.Attr("type", "music");
        writer.Attr("isVideo", false);
        writer.Attr("genre", song.Genres.Count > 0 ? song.Genres[0] : null);
        writer.Attr("musicBrainzId", song.Mbid?.Value.ToString());

        // OpenSubsonic's, for a client that heads a classical album's runs
        // with the piece. Only a classical work names one, so a pop album
        // stays a plain list. An attribute, so before the first child.
        writer.Attr("displayComposer", song.Work?.Composer);
        writer.Attr("displayAlbumArtist", song.DisplayAlbumArtist);

        // fonotecaAnalysis, and OpenSubsonic's own `bpm`: what the analyse
        // pass measured, each reading omitted where nothing measured it.
        if (song.Analysis is { } analysis)
        {
            writer.Attr("dynamicRange", analysis.DynamicRange);
            writer.Attr("albumDynamicRange", analysis.AlbumDynamicRange);
            writer.Attr("loudness", analysis.Loudness);
            writer.Attr("loudnessRange", analysis.LoudnessRange);
            writer.Attr("truePeak", analysis.TruePeak);
            writer.Attr("clipped", analysis.Clipped);
            writer.Attr("leadingSilence", analysis.LeadingSilence);
            writer.Attr("trailingSilence", analysis.TrailingSilence);
            writer.Attr("bpm", analysis.Bpm);
            writer.Attr("key", analysis.Key);
        }

        // OpenSubsonic's: each artist the artist line bills, once, in its
        // order, with the fields the spec requires and no more. Named as
        // getArtist names them, not as the sleeve prints them.
        writer.Children<(ArtistId Id, string Name)>("artists", song.Artists, WriteBilled);

        // The album's own billing, which a smart playlist's "albumArtist" asks.
        writer.Children<(ArtistId Id, string Name)>("albumArtists", song.AlbumArtists, WriteBilled);
        writer.Children("genres", song.Genres, WriteGenre);
        writer.Children<SongPiece>("works", song.Work?.Piece is { } piece ? [piece] : [], static (works, piece) =>
        {
            works.Attr("name", piece.Name);
            works.Attr("musicBrainzId", piece.Mbid?.Value.ToString());

            // fonotecaPerformance: the years its composer wrote it.
            if (piece.Composed is { } composed) works.Child("composed", span => WriteSpan(span, composed));
        });
        writer.Children<SongMovement>("movements", song.Work?.Movement is { } movement ? [movement] : [], static (movements, movement) =>
        {
            movements.Attr("name", movement.Name);
            movements.Attr("number", movement.Number);
            movements.Attr("count", movement.Count);
        });

        // OpenSubsonic's, named as the tag write's credit tags are, so a
        // client and the files agree on who did what.
        writer.Children("contributors", song.Contributors, static (contributors, contributor) =>
        {
            contributors.Attr("role", contributor.Role);
            contributors.Attr("subRole", contributor.SubRole);
            contributors.Child("artist", artist =>
            {
                artist.Attr("id", contributor.ArtistId is { } id ? SubsonicIds.Artist(id) : string.Empty);
                artist.Attr("name", contributor.Name);
                artist.Attr("musicBrainzId", contributor.Mbid?.Value.ToString());
            });
        });

        // fonotecaPerformance: when and where it was played, which the
        // protocol has no field for.
        if (song.Recorded is { } recorded)
        {
            writer.Child("recorded", session =>
            {
                if (recorded.Span is { } span) WriteSpan(session, span);
                if (recorded.Places.Count > 0) session.Strings("places", recorded.Places);
            });
        }

        // fonotecaTags: the listener's own tags placed on it, and nothing
        // where it has none.
        if (song.TagIds.Count > 0) writer.Strings("tagIds", song.TagIds);

        // OpenSubsonic's: the values the tag write puts in the file, for a
        // client that normalises from the API rather than the tags.
        if (song.ReplayGain is { } gain)
        {
            writer.Child("replayGain", replay =>
            {
                replay.Attr("trackGain", gain.TrackGain);
                replay.Attr("trackPeak", gain.TrackPeak);
                replay.Attr("albumGain", gain.AlbumGain);
                replay.Attr("albumPeak", gain.AlbumPeak);
            });
        }
    }

    private static void WriteBilled(ISubsonicWriter writer, (ArtistId Id, string Name) artist)
    {
        writer.Attr("id", SubsonicIds.Artist(artist.Id));
        writer.Attr("name", artist.Name);
    }

    /// <summary>Each known side of a span as OpenSubsonic's ItemDate: as partial as it was stated.</summary>
    private static void WriteSpan(ISubsonicWriter writer, DateSpan span)
    {
        foreach (var (name, date) in new[] { ("from", span.From), ("to", span.To) })
        {
            if (date is not { } known) continue;

            writer.Child(name, item =>
            {
                item.Attr("year", known.Year);
                item.Attr("month", known.Month);
                item.Attr("day", known.Day);
            });
        }
    }
}

/// <summary>An artist, as much of one as a client draws.</summary>
/// <param name="Pictured">
/// An upload or a provider's picture stands for them. A picture only on their
/// shelf is not looked for here, since that is a listing of the library root
/// per artist; the tag write puts one there from those two.
/// </param>
/// <param name="Bannered">The same, for their banner.</param>
internal sealed record SubsonicArtist(
    ArtistId Id,
    string Name,
    string? SortName,
    Mbid? Mbid,
    string? Portrait,
    int AlbumCount,
    bool Pictured,
    bool Bannered,
    DateTimeOffset? Starred,
    int? UserRating);

/// <summary>A release group, as an album.</summary>
/// <param name="Added">
/// When the library gained its first file, taken from the media file ids rather
/// than from a column: they are UUIDv7 and time-ordered, which is the same thing
/// the album list already sorts "added" by.
/// </param>
/// <param name="Duration">
/// Seconds, the sum of its songs' durations as each song states it; a song
/// whose length nothing measured adds nothing.
/// </param>
internal sealed record Album(
    ReleaseGroupId Id,
    string Name,
    string? Artist,
    ArtistId? ArtistId,
    int? Year,
    Mbid? Mbid,
    int SongCount,
    int Duration,
    Guid Added,
    DateTimeOffset? Created,
    IReadOnlyList<string> Genres,
    DateTimeOffset? Starred,
    IReadOnlyList<(ArtistId Id, string Name)> Artists,
    IReadOnlyList<string> ReleaseTypes,
    bool IsCompilation,
    int PlayCount,
    DateTimeOffset? Played,
    int? UserRating);

/// <summary>A media file, as a song.</summary>
/// <param name="Id">Already in its wire form: a catalogued file is <c>tr-</c>, anything else <c>fo-</c>.</param>
internal sealed record Song(
    string Id,
    string Title,
    string Path,
    string? Album,
    ReleaseGroupId? AlbumId,
    string? Artist,
    ArtistId? ArtistId,
    IReadOnlyList<(ArtistId Id, string Name)> Artists,
    int? Track,
    int? DiscNumber,
    int? Year,
    Mbid? Mbid,
    long SizeBytes,
    string ContentType,
    string Suffix,
    int? DurationSeconds,
    int? BitRateKbps,
    int? SampleRateHz,
    int? Channels,
    int? BitDepth,
    DateTimeOffset? Created,
    IReadOnlyList<string> Genres,
    SongReplayGain? ReplayGain,
    SongAnalysis? Analysis,
    SongWork? Work,
    IReadOnlyList<SongContributor> Contributors,
    SongRecorded? Recorded,
    DateTimeOffset? Starred,
    IReadOnlyList<string> TagIds,
    int PlayCount,
    DateTimeOffset? Played,
    int? UserRating,
    IReadOnlyList<(ArtistId Id, string Name)> AlbumArtists,
    string? DisplayAlbumArtist);

/// <summary>One credit, by the tag write's role; an artist the catalogue has no row for has no id.</summary>
internal sealed record SongContributor(string Role, string? SubRole, ArtistId? ArtistId, string Name, Mbid? Mbid);

/// <summary>When the recording was made and where; either may be all there is.</summary>
internal sealed record SongRecorded(DateSpan? Span, IReadOnlyList<string> Places);

/// <summary>ReplayGain 2.0, dB and linear peaks; the album values cover the song's album folder.</summary>
internal sealed record SongReplayGain(double? TrackGain, double? TrackPeak, double? AlbumGain, double? AlbumPeak);

/// <summary>
/// What the analyse pass heard in the file, each reading apart so a song with some of them states those.
/// </summary>
/// <param name="DynamicRange">The DR meter's figure, whole dB.</param>
/// <param name="AlbumDynamicRange">The album folder's DR, whole dB, only where every track has one.</param>
/// <param name="Loudness">EBU R128 integrated loudness, LUFS.</param>
/// <param name="LoudnessRange">EBU R128 loudness range, LU.</param>
/// <param name="TruePeak">Highest inter-sample peak, dBTP.</param>
/// <param name="Clipped">Whether the audio clips by <see cref="AudioAnalysis.Clipped"/>'s rule.</param>
/// <param name="LeadingSilence">Seconds before the first sound.</param>
/// <param name="TrailingSilence">Seconds after the last sound.</param>
/// <param name="Bpm">Tempo, whole beats per minute, only where Essentia was sure enough to tag it.</param>
/// <param name="Key">Musical key in ID3's notation ("C", "F#m"), where Essentia heard one.</param>
internal sealed record SongAnalysis(
    int? DynamicRange,
    int? AlbumDynamicRange,
    double? Loudness,
    double? LoudnessRange,
    double? TruePeak,
    bool? Clipped,
    double? LeadingSilence,
    double? TrailingSilence,
    int? Bpm,
    string? Key);

/// <summary>Who composed the work a song performs, and the piece and movement it is of a classical one.</summary>
internal sealed record SongWork(string? Composer, SongPiece? Piece, SongMovement? Movement);

/// <summary>The whole piece: the top of the work's parts chain, or the work itself.</summary>
internal sealed record SongPiece(string Name, Mbid? Mbid, DateSpan? Composed = null);

/// <summary>The part of the piece a song is; a number and a count only where the piece is its parent.</summary>
internal sealed record SongMovement(string Name, int? Number, int? Count);
