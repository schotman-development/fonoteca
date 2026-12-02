using System.Globalization;
using Fonoteca.Api.Endpoints;
using Fonoteca.Api.Library;
using Fonoteca.Api.Listening;
using Fonoteca.Data;
using Fonoteca.Domain.Catalogue;
using Microsoft.EntityFrameworkCore;

namespace Fonoteca.Api.Subsonic;

/// <summary>
/// The catalogue, read into the protocol's three shapes.
/// </summary>
/// <remarks>
/// Projections, not rules. Everything that decides something — the billing
/// line, a person's corrections, which media type a file is served as — is
/// called out to the code that already owns it; what is here is the joins and
/// the arithmetic between a row and an attribute.
///
/// <b>Whole lists are loaded and paged in memory, deliberately.</b>
/// <c>getArtists</c> has no paging in the protocol at all, and an album's
/// billing line is a nested collection that cannot be ordered in SQL without
/// costing more than the rows do. This is a library of hundreds of albums, not
/// a streaming service's catalogue; the day that stops being true, the shape to
/// change is this one.
/// </remarks>
public static partial class SubsonicEndpoints
{
    /// <summary>
    /// The artists the album list is billed to: everyone on an album's
    /// billing line, not only the first, as its <c>artists</c> name them.
    /// </summary>
    /// <remarks>
    /// Takes the albums rather than fetching them, because every caller already
    /// has them: an artist here is defined as somebody an album is billed to, so
    /// deriving one from the other twice would be the same expensive query run
    /// for the same answer. <paramref name="also"/> adds artists no album is
    /// billed to, with no albums: the loved composers <c>getStarred2</c> lists.
    /// </remarks>
    private static async Task<IReadOnlyList<SubsonicArtist>> ArtistsOfAsync(
        FonotecaDbContext db,
        IReadOnlyList<Album> albums,
        CancellationToken cancellationToken,
        IReadOnlyCollection<ArtistId>? also = null)
    {
        var counts = albums
            .SelectMany(album => album.Artists, (_, billed) => billed.Id)
            .CountBy(id => id)
            .ToDictionary();

        var billed = counts.Keys.Concat(also ?? []).Distinct().ToList();

        if (billed.Count == 0) return [];

        var described = await db.Artists
            .AsNoTracking()
            .Where(artist => billed.Contains(artist.Id))
            .Select(artist => new
            {
                artist.Id,
                artist.Name,
                artist.LatinName,
                artist.SortName,
                artist.Mbid,
                artist.PortraitUrl,
                artist.EditsJson,
                artist.BannerUrl,
                Uploaded = db.ArtistImages.Any(image =>
                    image.ArtistId == artist.Id && image.Kind == ArtistImageKind.Portrait.Name),
                BannerUploaded = db.ArtistImages.Any(image =>
                    image.ArtistId == artist.Id && image.Kind == ArtistImageKind.Banner.Name),
            })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var loved = await LovedAsync(db.Loves.Where(love => love.ArtistId != null && billed.Contains(love.ArtistId.Value)), love => love.ArtistId!.Value, cancellationToken)
            .ConfigureAwait(false);

        var rated = await RatedAsync(db.Ratings.Where(rating => rating.ArtistId != null && billed.Contains(rating.ArtistId.Value)), rating => rating.ArtistId!.Value, cancellationToken)
            .ConfigureAwait(false);

        return described
            .Select(artist => new SubsonicArtist(
                artist.Id,
                artist.LatinName ?? artist.Name,
                artist.SortName,
                artist.Mbid,
                artist.PortraitUrl,
                counts.GetValueOrDefault(artist.Id),
                Pictured(ArtistImageKind.Portrait, artist.Uploaded, artist.EditsJson, artist.PortraitUrl),
                Pictured(ArtistImageKind.Banner, artist.BannerUploaded, artist.EditsJson, artist.BannerUrl),
                loved.TryGetValue(artist.Id, out var starred) ? starred : null,
                rated.TryGetValue(artist.Id, out var stars) ? stars : null))
            .OrderBy(artist => artist.SortName ?? artist.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(artist => artist.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>Whether an upload or a provider's picture of this kind stands for an artist: what getCoverArt serves for it.</summary>
    private static bool Pictured(ArtistImageKind kind, bool uploaded, string? edits, string? provided) =>
        uploaded || PersonEdits.Apply(PersonEdits.Read(edits), kind.Name, provided) is { Length: > 0 };

    /// <summary>
    /// Every album the library holds files for.
    /// </summary>
    /// <remarks>
    /// <b>An album is a release group</b>, whether or not the pressing its files
    /// are is known, so an album known only as an album is still an album a
    /// client can browse and play. Its name and billing line come from the
    /// edition that stands for it, as on the album page.
    ///
    /// <b>Files, not tracks.</b> An album the catalogue knows about but owns
    /// nothing of is a gap on the Acquire screen; offering it to a client that
    /// would try to play it is the wrong answer to a different question.
    /// </remarks>
    private static async Task<IReadOnlyList<Album>> AlbumsAsync(
        FonotecaDbContext db,
        ArtistId? artist,
        CancellationToken cancellationToken,
        ReleaseGroupId? group = null)
    {
        var query = db.ReleaseGroups.AsNoTracking().Where(row => row.Files.Any());

        if (group is { } only) query = query.Where(row => row.Id == only);

        // Split: the files' lengths, their genres and the credits are three
        // collections, and in one query every file's length is joined to every
        // file's genres and every credit.
        var rows = await query
            .AsSplitQuery()
            .Select(row => new
            {
                row.Id,
                row.Title,
                row.Mbid,
                row.FirstReleaseYear,
                row.PrimaryType,
                row.SecondaryTypes,
                SongCount = row.Files.Count,

                // Each file's length in the order its song takes it, so the
                // album lasts what its songs add up to.
                Lengths = row.Files
                    .Select(file => file.Quality!.Duration
                        ?? (file.Track != null ? file.Track.Length : null)
                        ?? (file.Recording != null ? file.Recording.Duration : null))
                    .ToList(),

                // Ordered rather than aggregated: PostgreSQL has comparison
                // operators for uuid but no max() over it, and the query fails
                // with 42883. The ids are UUIDv7, so the largest is the newest.
                Added = row.Files
                    .OrderByDescending(file => file.Id)
                    .Select(file => file.Id)
                    .FirstOrDefault(),

                Created = row.Files.Min(file => file.LastModifiedUtc),

                row.EditsJson,
                row.Genres,
                RecordingGenres = row.Files
                    .Select(file => file.Recording != null ? file.Recording.Genres : null)
                    .ToList(),

                Credits = row.Credits
                    .OrderBy(credit => credit.Position)
                    .Select(credit => new
                    {
                        credit.ArtistId,
                        credit.CreditedAs,
                        credit.JoinPhrase,
                        Name = credit.Artist!.LatinName ?? credit.Artist!.Name,
                    })
                    .ToList(),
            })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var editions = await CatalogueEndpoints
            .EditionFactsAsync(db, [.. rows.Select(row => row.Id)], cancellationToken)
            .ConfigureAwait(false);

        var loved = await LovedAsync(db.Loves.Where(love => love.ReleaseGroupId != null), love => love.ReleaseGroupId!.Value, cancellationToken)
            .ConfigureAwait(false);

        var rated = await RatedAsync(db.Ratings.Where(rating => rating.ReleaseGroupId != null), rating => rating.ReleaseGroupId!.Value, cancellationToken)
            .ConfigureAwait(false);

        var played = await PlayCounts.OfAlbumsAsync(db, cancellationToken).ConfigureAwait(false);

        var various = await db.Artists
            .AsNoTracking()
            .Where(row => row.Mbid == CatalogueTags.VariousArtists)
            .Select(row => (ArtistId?)row.Id)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        var albums = rows
            .Select(row =>
            {
                var display = CatalogueEndpoints.DisplayEdition(editions[row.Id]);
                var edits = PersonEdits.Combine(row.EditsJson, display?.EditsJson);

                var billed = display is { Artists.Count: > 0 }
                    ? display.Artists.Select(credit => (credit.ArtistId, credit.CreditedAs, credit.Name, credit.JoinPhrase)).ToList()
                    : row.Credits.Select(credit => (credit.ArtistId, credit.CreditedAs, credit.Name, credit.JoinPhrase)).ToList();

                var line = CatalogueEndpoints.CreditLine(billed.Select(credit => (credit.CreditedAs ?? credit.Name, credit.JoinPhrase)));
                var heard = played.GetValueOrDefault(row.Id);

                return new Album(
                    row.Id,
                    PersonEdits.Apply(edits, "title", row.Title) ?? row.Title,
                    PersonEdits.Apply(edits, "credit", line),
                    billed.Count == 0 ? null : billed[0].ArtistId,
                    Year(edits, "firstReleaseYear", CatalogueEndpoints.AlbumYear(row.FirstReleaseYear, editions[row.Id])),
                    row.Mbid,
                    row.SongCount,
                    row.Lengths.Sum(length => length is { } measured ? (int)Math.Round(measured.TotalSeconds) : 0),
                    row.Added.Value,
                    Minted(row.Added.Value) ?? row.Created,
                    FileGenres.OfAlbum(row.Genres, row.RecordingGenres),
                    loved.TryGetValue(row.Id, out var starred) ? starred : null,
                    [.. billed.DistinctBy(credit => credit.ArtistId).Select(credit => (credit.ArtistId, credit.Name))],

                    // Spelt as the files' RELEASETYPE is, and a compilation
                    // as their COMPILATION is: billed to Various Artists.
                    [.. CatalogueTags.ReleaseTypesOf(row.PrimaryType, row.SecondaryTypes).Select(type => type.ToLowerInvariant())],
                    various is { } compilers && billed.Any(credit => credit.ArtistId == compilers),
                    heard.Plays,
                    heard.Plays > 0 ? heard.Last : null,
                    rated.TryGetValue(row.Id, out var stars) ? stars : null);
            })
            .ToList();

        if (artist is not { } billedTo) return albums;

        var appearsOn = await AppearancesAsync(db, billedTo, cancellationToken).ConfigureAwait(false);

        return albums
            .Where(album => album.Artists.Any(billed => billed.Id == billedTo) || appearsOn.Contains(album.Id))
            .ToList();
    }

    /// <summary>The albums holding a song billed to the artist, whoever the album itself is billed to.</summary>
    /// <remarks>
    /// So an artist billed only on songs — a guest on one track, a choir on a
    /// classical album — has a page with something on it. Only the page:
    /// <c>getArtists</c> still lists the artists albums are billed to (the
    /// owner's choice, over 570 more mostly classical performers).
    /// </remarks>
    private static async Task<HashSet<ReleaseGroupId>> AppearancesAsync(
        FonotecaDbContext db,
        ArtistId artist,
        CancellationToken cancellationToken) =>
        (await db.MediaFiles
            .AsNoTracking()
            .Where(file => file.ReleaseGroupId != null
                && file.RecordingId != null
                && db.ArtistCredits.Any(credit => credit.ArtistId == artist && credit.RecordingId == file.RecordingId))
            .Select(file => file.ReleaseGroupId!.Value)
            .Distinct()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false))
        .ToHashSet();

    /// <summary>
    /// When a UUIDv7 was made: its first 48 bits are Unix milliseconds. Null
    /// for any other kind of id.
    /// </summary>
    private static DateTimeOffset? Minted(Guid id)
    {
        if (id.Version != 7)
        {
            return null;
        }

        var bytes = id.ToByteArray(bigEndian: true);
        var milliseconds = 0L;
        for (var i = 0; i < 6; i++)
        {
            milliseconds = (milliseconds << 8) | bytes[i];
        }

        return DateTimeOffset.FromUnixTimeMilliseconds(milliseconds);
    }

    private static int? Year(IReadOnlyDictionary<string, string?> edits, string field, int? stated)
    {
        var edited = PersonEdits.Apply(
            edits,
            field,
            stated?.ToString(CultureInfo.InvariantCulture));

        return int.TryParse(edited, NumberStyles.Integer, CultureInfo.InvariantCulture, out var year)
            ? year
            : null;
    }

    private static Task<IReadOnlyList<Song>> SongsAsync(
        FonotecaDbContext db,
        ReleaseGroupId? album,
        CancellationToken cancellationToken,
        MediaFileId? file = null)
    {
        var query = db.MediaFiles.AsNoTracking();

        if (album is { } group) query = query.Where(row => row.ReleaseGroupId == group);
        if (file is { } one) query = query.Where(row => row.Id == one);

        return SongsAsync(db, query, cancellationToken);
    }

    private static async Task<IReadOnlyList<Song>> SearchSongsAsync(
        FonotecaDbContext db,
        string? pattern,
        int offset,
        int count,
        CancellationToken cancellationToken)
    {
        var query = db.MediaFiles.AsNoTracking();

        if (pattern is not null)
        {
            query = query.Where(row =>
                EF.Functions.ILike(row.Path, pattern, "\\")
                || (row.Recording != null
                    && EF.Functions.ILike(row.Recording.Title, pattern, "\\")));
        }

        var page = query.OrderBy(row => row.Path).Skip(offset).Take(count);

        return await SongsAsync(db, page, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<IReadOnlyList<Song>> SongsAsync(
        FonotecaDbContext db,
        IQueryable<MediaFile> files,
        CancellationToken cancellationToken)
    {
        var rows = await files
            .Select(file => new SongRow(
                file.Id,
                file.Path,
                file.SizeBytes,
                file.LastModifiedUtc,
                file.ReleaseGroupId,
                file.Recording != null ? file.Recording.Title : null,
                file.Recording != null ? file.Recording.Duration : null,
                file.Recording != null ? file.Recording.Mbid : null,
                file.Track != null ? file.Track.Title : null,
                file.Track != null ? (int?)file.Track.Position : null,
                file.Track != null ? (int?)file.Track.DiscNumber : null,
                file.Track != null ? file.Track.Length : null,
                file.FolderPosition,
                file.TagDiscNumber,
                file.TagTrackNumber,
                file.ReleaseGroup != null ? file.ReleaseGroup.Title : null,
                file.ReleaseGroup != null ? file.ReleaseGroup.FirstReleaseYear : null,
                file.Release != null ? file.Release.ReleasedYear : null,
                file.ReleaseGroup != null ? file.ReleaseGroup.EditsJson : null,
                file.Release != null ? file.Release.EditsJson : null,
                file.ReleaseGroup != null ? file.ReleaseGroup.Genres : null,
                file.Recording != null ? file.Recording.Genres : null,
                file.RecordingId,
                file.Recording != null ? file.Recording.WorkId : null,
                // No ternary on the navigation: a null one yields an empty
                // collection through the join EF writes, where `new List<>()`
                // is not something it can translate at all.
                file.Release!.Credits
                    .OrderBy(credit => credit.Position)
                    .Select(credit => new CreditRow(
                        credit.ArtistId,
                        credit.CreditedAs ?? (credit.Artist!.LatinName ?? credit.Artist!.Name),
                        credit.JoinPhrase,
                        credit.Artist!.LatinName ?? credit.Artist!.Name))
                    .ToList(),
                file.ReleaseGroup!.Credits
                    .OrderBy(credit => credit.Position)
                    .Select(credit => new CreditRow(
                        credit.ArtistId,
                        credit.CreditedAs ?? (credit.Artist!.LatinName ?? credit.Artist!.Name),
                        credit.JoinPhrase,
                        credit.Artist!.LatinName ?? credit.Artist!.Name))
                    .ToList(),
                file.Recording!.Credits
                    .OrderBy(credit => credit.Position)
                    .Select(credit => new CreditRow(
                        credit.ArtistId,
                        credit.CreditedAs ?? (credit.Artist!.LatinName ?? credit.Artist!.Name),
                        credit.JoinPhrase,
                        credit.Artist!.LatinName ?? credit.Artist!.Name))
                    .ToList()))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        rows = await WithAudioAsync(db, rows, cancellationToken).ConfigureAwait(false);

        var albums = await AlbumLoudness.ForAsync(db, rows.Select(row => row.Path), cancellationToken).ConfigureAwait(false);

        var works = await SongWorksAsync(
                db,
                rows.Where(row => row.Work is not null).Select(row => row.Work!.Value),
                cancellationToken)
            .ConfigureAwait(false);

        var performances = await SongPerformancesAsync(db, rows, cancellationToken).ConfigureAwait(false);

        // A song is loved on its recording, or on itself before it had one.
        var recordings = rows.Where(row => row.Recording is not null).Select(row => row.Recording!.Value).Distinct().ToList();
        var ids = rows.Select(row => row.Id).ToList();
        var lovedSongs = await LovedSongsAsync(db, recordings, cancellationToken).ConfigureAwait(false);
        var lovedFiles = await LovedAsync(db.Loves.Where(love => love.MediaFileId != null && ids.Contains(love.MediaFileId.Value)), love => love.MediaFileId!.Value, cancellationToken)
            .ConfigureAwait(false);

        var ratedSongs = await RatedSongsAsync(db, recordings, cancellationToken).ConfigureAwait(false);
        var ratedFiles = await RatedAsync(db.Ratings.Where(rating => rating.MediaFileId != null && ids.Contains(rating.MediaFileId.Value)), rating => rating.MediaFileId!.Value, cancellationToken)
            .ConfigureAwait(false);

        var tags = await SongTagsAsync(db, recordings, ids, cancellationToken).ConfigureAwait(false);

        var played = await PlayCounts.OfSongsAsync(db, recordings, ids, cancellationToken).ConfigureAwait(false);

        // The album folder first: two rips of one album are one album here, and
        // interleaving them would play every track twice in a row.
        return rows
            .OrderBy(row => AlbumFolder.Of(row.Path), StringComparer.Ordinal)
            .ThenBy(row => row.DiscNumber ?? 1)
            .ThenBy(row => row.Position ?? int.MaxValue)
            .ThenBy(row => row.FolderPosition ?? int.MaxValue)
            .ThenBy(row => AlbumFolder.SortKey(row.Path), StringComparer.Ordinal)
            .ThenBy(row => row.Path, StringComparer.Ordinal)
            .Select(row => Describe(
                row,
                albums.GetValueOrDefault(AlbumFolder.Of(row.Path))?.ReplayGain,
                albums.GetValueOrDefault(AlbumFolder.Of(row.Path))?.DynamicRange,
                row.Work is { } work ? AsPerformed(works.GetValueOrDefault(work), row.RecordingTitle) : null,
                row.Recording is { } recording ? performances.GetValueOrDefault(recording) : default,
                row.Recording is { } song && lovedSongs.TryGetValue(song, out var loved) ? loved
                    : lovedFiles.TryGetValue(row.Id, out var own) ? own : null,
                [.. (row.Recording is { } tagged ? tags.Songs[tagged] : tags.Files[row.Id]).Order().Select(SubsonicIds.Tag)],
                row.Recording is { } heard
                    ? played.Recordings.GetValueOrDefault(heard)
                    : played.Files.GetValueOrDefault(row.Id),
                row.Recording is { } rated && ratedSongs.TryGetValue(rated, out var recordingStars) ? recordingStars
                    : ratedFiles.TryGetValue(row.Id, out var fileStars) ? fileStars : null))
            .ToList();
    }

    /// <summary>
    /// The audio's own readings, asked apart from the row: a complex property in
    /// the projection beside the credits makes EF read every column of the file,
    /// the waveform and the embedding with them.
    /// </summary>
    private static async Task<List<SongRow>> WithAudioAsync(
        FonotecaDbContext db,
        List<SongRow> rows,
        CancellationToken cancellationToken)
    {
        var ids = rows.Select(row => row.Id).ToList();
        var audio = await db.MediaFiles
            .AsNoTracking()
            .Where(file => ids.Contains(file.Id))
            .Select(file => new { file.Id, file.Quality, file.Measurement, file.TempoAndKey })
            .ToDictionaryAsync(file => file.Id, cancellationToken)
            .ConfigureAwait(false);

        return [.. rows.Select(row => audio.GetValueOrDefault(row.Id) is { } own
            ? row with { Quality = own.Quality, Measurement = own.Measurement, TempoAndKey = own.TempoAndKey }
            : row)];
    }

    /// <summary>These files as songs, by file, as a client is shown them.</summary>
    internal static async Task<Dictionary<MediaFileId, Song>> SongsOfAsync(
        FonotecaDbContext db,
        IReadOnlyCollection<MediaFileId> files,
        CancellationToken cancellationToken) =>
        (await SongsAsync(db, db.MediaFiles.AsNoTracking().Where(file => files.Contains(file.Id)), cancellationToken).ConfigureAwait(false))
            .ToDictionary(song => SubsonicIds.AsSong(song.Id)!.Value);

    /// <summary>
    /// When each of these songs was first loved: on its recording, or on any
    /// copy loved as itself before it was identified, so every copy agrees.
    /// </summary>
    private static async Task<Dictionary<RecordingId, DateTimeOffset>> LovedSongsAsync(
        FonotecaDbContext db,
        List<RecordingId> recordings,
        CancellationToken cancellationToken)
    {
        var onRecordings = await db.Loves
            .AsNoTracking()
            .Where(love => love.RecordingId != null && recordings.Contains(love.RecordingId.Value))
            .Select(love => new { Recording = love.RecordingId!.Value, love.LovedUtc })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var onCopies = await db.MediaFiles
            .AsNoTracking()
            .Where(file => file.RecordingId != null && recordings.Contains(file.RecordingId.Value))
            .SelectMany(file => db.Loves.Where(love => love.MediaFileId == file.Id), (file, love) => new { Recording = file.RecordingId!.Value, love.LovedUtc })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return onRecordings
            .Concat(onCopies)
            .GroupBy(love => love.Recording)
            .ToDictionary(song => song.Key, song => song.Min(love => love.LovedUtc));
    }

    /// <summary>
    /// The stars of each of these songs: on its recording, or on a copy rated as
    /// itself before it was identified; where two disagree, the newer.
    /// </summary>
    private static async Task<Dictionary<RecordingId, int>> RatedSongsAsync(
        FonotecaDbContext db,
        List<RecordingId> recordings,
        CancellationToken cancellationToken)
    {
        var onRecordings = await db.Ratings
            .AsNoTracking()
            .Where(rating => rating.RecordingId != null && recordings.Contains(rating.RecordingId.Value))
            .Select(rating => new { Recording = rating.RecordingId!.Value, rating.Value, rating.RatedUtc })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var onCopies = await db.MediaFiles
            .AsNoTracking()
            .Where(file => file.RecordingId != null && recordings.Contains(file.RecordingId.Value))
            .SelectMany(file => db.Ratings.Where(rating => rating.MediaFileId == file.Id), (file, rating) => new { Recording = file.RecordingId!.Value, rating.Value, rating.RatedUtc })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return onRecordings
            .Concat(onCopies)
            .GroupBy(rating => rating.Recording)
            .ToDictionary(song => song.Key, song => song.MaxBy(rating => rating.RatedUtc)!.Value);
    }

    /// <summary>The stars of each of these ratings, by what it rates.</summary>
    private static async Task<Dictionary<TKey, int>> RatedAsync<TKey>(
        IQueryable<Rating> ratings,
        Func<Rating, TKey> key,
        CancellationToken cancellationToken)
        where TKey : notnull =>
        (await ratings.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false)).ToDictionary(key, rating => rating.Value);

    /// <summary>When each of these loves was given, by what it loves.</summary>
    private static async Task<Dictionary<TKey, DateTimeOffset>> LovedAsync<TKey>(
        IQueryable<Love> loves,
        Func<Love, TKey> key,
        CancellationToken cancellationToken)
        where TKey : notnull =>
        (await loves.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false)).ToDictionary(key, love => love.LovedUtc);

    /// <summary>Who played on each recording and wrote what it plays, and when and where it was played.</summary>
    /// <remarks>
    /// <b>The credits are the tag write's</b> (<see cref="CreditTags.Role"/>),
    /// the recording's links and then its work's, each role, part and artist
    /// once: a session over five days is five conductor links to one man. An
    /// artist is the catalogue's where it has a row with that MBID, named as
    /// the catalogue names them; otherwise as the link credits them, with no
    /// id, since a contribution mints no artist (the owner's choice: a client
    /// draws an empty id as text, where an id of nothing opens an error).
    /// </remarks>
    private static async Task<Dictionary<RecordingId, (IReadOnlyList<SongContributor> Contributors, SongRecorded? Recorded)>> SongPerformancesAsync(
        FonotecaDbContext db,
        IReadOnlyList<SongRow> rows,
        CancellationToken cancellationToken)
    {
        var recordings = rows.Where(row => row.Recording is not null).Select(row => row.Recording!.Value).Distinct().ToList();

        if (recordings.Count == 0) return [];

        var workOf = rows
            .Where(row => row.Recording is not null && row.Work is not null)
            .DistinctBy(row => row.Recording)
            .ToDictionary(row => row.Recording!.Value, row => row.Work!.Value);
        var works = workOf.Values.Distinct().ToList();

        var links = await db.Contributions
            .AsNoTracking()
            .Where(link => (link.RecordingId != null && recordings.Contains(link.RecordingId.Value))
                || (link.WorkId != null && works.Contains(link.WorkId.Value)))
            .OrderBy(link => link.Position)
            .Select(link => new { link.RecordingId, link.WorkId, link.Type, link.Attributes, link.ArtistMbid, link.Name, link.Begin, link.End })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var sessions = (await db.RecordingSessions
                .AsNoTracking()
                .Where(session => recordings.Contains(session.RecordingId))
                .OrderBy(session => session.Position)
                .Select(session => new { session.RecordingId, session.Type, session.Name, session.Begin, session.End })
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false))
            .ToLookup(session => session.RecordingId);

        var mbids = links.Where(link => link.ArtistMbid is not null).Select(link => link.ArtistMbid!.Value).Distinct().ToList();

        var artists = (await db.Artists
                .AsNoTracking()
                .Where(artist => artist.Mbid != null && mbids.Contains(artist.Mbid.Value))
                .Select(artist => new { Mbid = artist.Mbid!.Value, artist.Id, Name = artist.LatinName ?? artist.Name })
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false))
            .DistinctBy(artist => artist.Mbid)
            .ToDictionary(artist => artist.Mbid);

        var onRecording = links.Where(link => link.RecordingId is not null).ToLookup(link => link.RecordingId!.Value);
        var onWork = links.Where(link => link.WorkId is not null).ToLookup(link => link.WorkId!.Value);

        return recordings.ToDictionary(recording => recording, recording =>
        {
            var own = onRecording[recording].ToList();
            var all = workOf.TryGetValue(recording, out var work) ? own.Concat(onWork[work]) : own;

            IReadOnlyList<SongContributor> contributors =
            [
                .. all
                    .Select(link => (Link: link, Role: CreditTags.Role(link.Type, link.Attributes)))
                    .Where(credit => credit.Role is not null)
                    .Where(credit => credit.Link.ArtistMbid is not { } mbid || !CatalogueEndpoints.Nobody.Contains(mbid))
                    .Select(credit => credit.Link.ArtistMbid is { } mbid && artists.TryGetValue(mbid, out var artist)
                        ? new SongContributor(credit.Role!.Value.Tag.ToLowerInvariant(), credit.Role.Value.Part, artist.Id, artist.Name, mbid)
                        : new SongContributor(credit.Role!.Value.Tag.ToLowerInvariant(), credit.Role.Value.Part, null, credit.Link.Name, credit.Link.ArtistMbid))
                    .DistinctBy(contributor => (contributor.Role, contributor.SubRole, contributor.Mbid?.Value.ToString() ?? contributor.Name)),
            ];

            var (span, places) = Performance.Recorded(
                sessions[recording].Select(session => (session.Type, session.Name, session.Begin, session.End)),
                own.Select(link => (link.Type, link.Attributes, link.Begin, link.End)));

            return (contributors, span is null && places.Count == 0 ? null : new SongRecorded(span, places));
        });
    }

    /// <summary>Who composed each work the songs perform, and the piece and movement of a classical one.</summary>
    /// <remarks>
    /// <b>A piece is named only for a classical work</b>, by the Composers
    /// page's rule (<see cref="ClassicalWorks"/>) over every held performance,
    /// so a client heading runs with pieces leaves a pop album alone. A type is
    /// asked only of a piece recorded whole, never of a movement: MusicBrainz
    /// types a song cycle's parts <c>Song</c>, and a film score's suites
    /// <c>Soundtrack</c> on the whole, which the owner keeps among the pieces
    /// (2026-10-19) — there the piece's type is its form and nothing more.
    /// The piece is the top of the chain, as the album page heads a run with.
    ///
    /// <b>A movement's number and count only where its parent is the piece</b>:
    /// deeper down, a number is its place in an act, not in the opera.
    ///
    /// <b>The composers are the work's, else the piece's</b>, since a parent
    /// minted from a stub has no writers until it is described. Named as the
    /// catalogue names them where it has a row, so in Latin script.
    /// </remarks>
    private static async Task<Dictionary<WorkId, SongWork>> SongWorksAsync(
        FonotecaDbContext db,
        IEnumerable<WorkId> performed,
        CancellationToken cancellationToken)
    {
        var ids = performed.Distinct().ToList();

        if (ids.Count == 0) return [];

        var parents = await CatalogueEndpoints.WorkParentsAsync(db, cancellationToken).ConfigureAwait(false);
        var pieces = ids.ToDictionary(
            id => id,
            id => parents.TryGetValue(id, out var parent) ? WorkTree.Top(parent, parents) : id);
        var wanted = ids
            .Concat(pieces.Values)
            .Concat(ids.Where(parents.ContainsKey).Select(id => parents[id]))
            .Distinct()
            .ToList();

        var works = await db.Works
            .AsNoTracking()
            .Where(work => wanted.Contains(work.Id))
            .Select(work => new WorkFacts(work.Id, work.LatinTitle ?? work.Title, work.Mbid, work.Type, work.Position, work.PartCount, work.ComposedBegin, work.ComposedEnd, work.Key, work.Languages))
            .ToDictionaryAsync(work => work.Id, cancellationToken)
            .ConfigureAwait(false);

        var performances = await db.Recordings
            .AsNoTracking()
            .Where(recording => recording.WorkId != null && ids.Contains(recording.WorkId.Value) && recording.Files.Any())
            .Select(recording => new
            {
                Work = recording.WorkId!.Value,
                recording.Genres,
                Albums = recording.Files
                    .Select(file => file.ReleaseGroup == null ? null : file.ReleaseGroup.Genres)
                    .ToList(),
                On = recording.Files.Select(file => file.ReleaseGroupId).ToList(),
            })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var borrowed = await CatalogueEndpoints.BorrowedVotesAsync(
                db, [.. performances.SelectMany(performance => performance.On)], cancellationToken)
            .ConfigureAwait(false);

        var classical = performances
            .GroupBy(performance => performance.Work)
            .Where(work => !ClassicalWorks.IsStandaloneSong(works[work.Key].Type, works[pieces[work.Key]].Type))
            .Where(work => ClassicalWorks.Is(
                    pieces[work.Key] == work.Key ? works[work.Key].Type : null,
                    work.SelectMany(performance => performance.Albums.Prepend(performance.Genres)))
                || ClassicalWorks.ByItsAlbums(
                    works[pieces[work.Key]].Type,
                    borrowed.Of(work.SelectMany(performance => performance.On)))
                || ClassicalWorks.ByItsForm(
                    works[pieces[work.Key]].Type,
                    work.SelectMany(performance => performance.Albums.Prepend(performance.Genres))
                        .Concat(borrowed.Of(work.SelectMany(performance => performance.On)))))
            .Select(work => work.Key)
            .ToHashSet();

        var credited = await db.Contributions
            .AsNoTracking()
            .Where(credit => credit.Type == CatalogueEndpoints.ComposerLink
                && credit.WorkId != null
                && wanted.Contains(credit.WorkId.Value))
            .OrderBy(credit => credit.Position)
            .Select(credit => new { Work = credit.WorkId!.Value, credit.ArtistMbid, credit.Name })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var mbids = credited
            .Where(credit => credit.ArtistMbid is not null)
            .Select(credit => credit.ArtistMbid!.Value)
            .Distinct()
            .ToList();

        var names = (await db.Artists
                .AsNoTracking()
                .Where(artist => artist.Mbid != null && mbids.Contains(artist.Mbid.Value))
                .Select(artist => new { Mbid = artist.Mbid!.Value, Name = artist.LatinName ?? artist.Name })
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false))
            .DistinctBy(artist => artist.Mbid)
            .ToDictionary(artist => artist.Mbid, artist => artist.Name);

        var composers = credited
            .Where(credit => credit.ArtistMbid is not { } mbid || !CatalogueEndpoints.Nobody.Contains(mbid))
            .ToLookup(
                credit => credit.Work,
                credit => credit.ArtistMbid is { } mbid && names.TryGetValue(mbid, out var name) ? name : credit.Name);

        string? ComposersOf(WorkId work) =>
            composers[work].Distinct().ToList() is { Count: > 0 } named ? string.Join(", ", named) : null;

        return ids.ToDictionary(id => id, id =>
        {
            var piece = pieces[id];
            var composer = ComposersOf(id) ?? ComposersOf(piece);

            if (!classical.Contains(id)) return new SongWork(composer, null, null);

            var whole = works[piece];

            return new SongWork(
                composer,
                PieceOf(whole),
                piece == id ? null : MovementOf(works[id], works[parents[id]], whole));
        });
    }

    /// <summary>
    /// The work as one recording of it performs it: unnumbered where the
    /// recording's own title states another movement than the work's name,
    /// which is the work's title after the piece, numeral and all
    /// (<see cref="MovementNumbers"/>).
    /// </summary>
    private static SongWork? AsPerformed(SongWork? work, string? recordingTitle) =>
        work?.Movement is { Number: not null } movement
        && recordingTitle is not null
        && MovementNumbers.Disagree(recordingTitle, movement.Name)
            ? work with { Movement = movement with { Number = null } }
            : work;

    private static SongPiece PieceOf(WorkFacts whole) =>
        new(whole.Title, whole.Mbid, Performance.Span([(whole.ComposedBegin, whole.ComposedEnd)]));

    /// <summary>A part of the piece, named without the piece in front; numbered only where the piece is its parent.</summary>
    private static SongMovement MovementOf(WorkFacts part, WorkFacts parent, WorkFacts whole)
    {
        var direct = parent.Id == whole.Id;

        return new SongMovement(
            MovementTitles.Without(part.Title, whole.Title) ?? MovementTitles.Without(part.Title, parent.Title) ?? part.Title,
            direct ? part.Position : null,
            direct ? parent.PartCount : null);
    }

    /// <summary>
    /// One file, as a song.
    /// </summary>
    /// <remarks>
    /// <b>A duration is taken from whatever measured it, in order:</b> the probe
    /// pass, then the track length MusicBrainz prints, then the recording's.
    /// Only the first is about this file — the other two are about the music —
    /// but a client with no duration has no progress bar and no seeking, and a
    /// printed length is a far better answer than none.
    ///
    /// <b>The media type comes from the same allowlist the file endpoints
    /// use</b>, never from the extension itself, so what a client is told a song
    /// is and what the bytes are served as cannot drift apart.
    /// </remarks>
    private static Song Describe(
        SongRow row,
        (double Gain, double Peak)? album,
        int? albumDynamicRange,
        SongWork? work,
        (IReadOnlyList<SongContributor> Contributors, SongRecorded? Recorded) performance,
        DateTimeOffset? starred,
        IReadOnlyList<string> tagIds,
        PlayCounts.Count played,
        int? userRating)
    {
        var edits = PersonEdits.Combine(row.AlbumEdits, row.PressingEdits);

        // The pressing's billing line where one is claimed, the album's own
        // otherwise.
        var albumCredits = row.AlbumCredits.Count > 0 ? row.AlbumCredits : row.GroupCredits;

        var albumLine = CatalogueEndpoints.CreditLine(
            albumCredits.Select(credit => (credit.Name, credit.JoinPhrase)));

        var ownLine = CatalogueEndpoints.CreditLine(
            row.RecordingCredits.Select(credit => (credit.Name, credit.JoinPhrase)));

        // Whoever the artist line bills, the recording's own over the album's.
        var billed = row.RecordingCredits.Count > 0 ? row.RecordingCredits : albumCredits;

        var duration = row.Quality?.Duration ?? row.TrackLength ?? row.RecordingDuration;
        var preview = FilePreview.Of(row.Path);

        return new Song(
            SubsonicIds.Song(row.Id),
            row.TrackTitle ?? row.RecordingTitle ?? System.IO.Path.GetFileNameWithoutExtension(row.Path),
            row.Path,
            row.AlbumTitle is null
                ? null
                : PersonEdits.Apply(edits, "title", row.AlbumTitle) ?? row.AlbumTitle,
            row.AlbumId,
            ownLine ?? PersonEdits.Apply(edits, "credit", albumLine),
            billed.Select(credit => (ArtistId?)credit.ArtistId).FirstOrDefault(),
            [.. billed.DistinctBy(credit => credit.ArtistId).Select(credit => (credit.ArtistId, credit.ArtistName))],
            // The pressing's numbers where one is claimed, otherwise the file's
            // own: what the file says about itself, never a number made up.
            row.Position ?? row.TagTrack,
            row.DiscNumber ?? row.TagDisc,
            row.AlbumYear is { } first
                ? Year(edits, "firstReleaseYear", first)
                : Year(edits, "releasedYear", row.PressingYear),
            row.RecordingMbid,
            row.SizeBytes,
            preview.MediaType,
            System.IO.Path.GetExtension(row.Path).TrimStart('.').ToLowerInvariant(),
            duration is { } measured ? (int)Math.Round(measured.TotalSeconds) : null,
            row.Quality is { } quality ? (int)(quality.BitrateBps / 1000) : null,
            row.Quality?.SampleRateHz,
            row.Quality?.Channels,

            // The depth the audio really uses, as the upgrade list trusts it.
            AudioAnalysis.Decided(row.Quality, row.Measurement)?.BitDepth,
            // First seen by the scan, as an album's is and as a smart playlist's "added" asks.
            Minted(row.Id.Value) ?? row.LastModifiedUtc,
            FileGenres.Of(row.AlbumGenres, row.RecordingGenres),
            row.Measurement is null && album is null
                ? null
                : new SongReplayGain(
                    AudioAnalysis.TrackGain(row.Measurement),
                    AudioAnalysis.TrackPeak(row.Measurement),
                    album?.Gain,
                    album?.Peak),
            Analysed(row.Measurement, row.TempoAndKey, albumDynamicRange),
            work,
            performance.Contributors ?? [],
            performance.Recorded,
            starred,
            tagIds,
            played.Plays,
            played.Plays > 0 ? played.Last : null,
            userRating,
            [.. row.GroupCredits.DistinctBy(credit => credit.ArtistId).Select(credit => (credit.ArtistId, credit.ArtistName))],
            CatalogueEndpoints.CreditLine(row.GroupCredits.Select(credit => (credit.Name, credit.JoinPhrase))));
    }

    /// <summary>The readings of the analyse pass a song states, or null where nothing was measured.</summary>
    private static SongAnalysis? Analysed(AudioMeasurement? measurement, TempoAndKey? tempoAndKey, int? albumDynamicRange)
    {
        if (measurement is null && tempoAndKey is null) return null;

        return new SongAnalysis(
            AudioAnalysis.DynamicRange(measurement),
            albumDynamicRange,
            Rounded(measurement?.IntegratedLufs),
            Rounded(measurement?.LoudnessRangeLu),
            Rounded(measurement?.TruePeakDbtp),
            measurement is null ? null : AudioAnalysis.Clipped(measurement),
            Rounded(measurement?.LeadingSilenceSeconds),
            Rounded(measurement?.TrailingSilenceSeconds),
            TempoAndKey.TagBpm(tempoAndKey),
            TempoAndKey.TagKey(tempoAndKey));
    }

    private static double? Rounded(double? reading) => reading is { } value ? Math.Round(value, 2) : null;

    /// <summary>One media file and everything around it a song element needs.</summary>
    private sealed record SongRow(
        MediaFileId Id,
        string Path,
        long SizeBytes,
        DateTimeOffset LastModifiedUtc,
        ReleaseGroupId? AlbumId,
        string? RecordingTitle,
        TimeSpan? RecordingDuration,
        Mbid? RecordingMbid,
        string? TrackTitle,
        int? Position,
        int? DiscNumber,
        TimeSpan? TrackLength,
        int? FolderPosition,
        int? TagDisc,
        int? TagTrack,
        string? AlbumTitle,
        int? AlbumYear,
        int? PressingYear,
        string? AlbumEdits,
        string? PressingEdits,
        string? AlbumGenres,
        string? RecordingGenres,
        RecordingId? Recording,
        WorkId? Work,
        List<CreditRow> AlbumCredits,
        List<CreditRow> GroupCredits,
        List<CreditRow> RecordingCredits)
    {
        public AudioQuality? Quality { get; init; }

        public AudioMeasurement? Measurement { get; init; }

        public TempoAndKey? TempoAndKey { get; init; }
    }

    /// <summary>What a song's piece and movement are worded from.</summary>
    private sealed record WorkFacts(
        WorkId Id,
        string Title,
        Mbid? Mbid,
        string? Type,
        int? Position,
        int? PartCount,
        string? ComposedBegin,
        string? ComposedEnd,
        string? Key,
        string? Languages);

    /// <summary>One line of a billing, already resolved to what it prints, and the artist's own name.</summary>
    private sealed record CreditRow(ArtistId ArtistId, string Name, string? JoinPhrase, string ArtistName);
}
