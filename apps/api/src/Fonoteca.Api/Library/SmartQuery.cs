using System.Buffers.Binary;
using System.Globalization;
using System.Linq.Expressions;
using System.Security.Cryptography;
using System.Text;
using Fonoteca.Api.Endpoints;
using Fonoteca.Data;
using Fonoteca.Domain.Catalogue;
using Microsoft.EntityFrameworkCore;

namespace Fonoteca.Api.Library;

/// <summary>
/// A smart playlist's rules as one query, and the songs they come to.
/// </summary>
/// <remarks>
/// <b>The rules are a <c>WHERE</c> over files, in SQL</b> — every condition an
/// expression EF translates, the groups folded with <c>AND</c> and <c>OR</c> — so
/// a library of 100,000 files is never read into memory to be filtered. What
/// comes back is the matching files' few columns; the song is chosen, ordered
/// and cut in memory from those, because "the best copy of each recording"
/// is <see cref="PlaylistFile.Best"/>'s rule and is not written twice.
///
/// A file no recording is known for is not a song and is never in one.
/// </remarks>
internal static partial class SmartQuery
{
    private static readonly string[] Composers = ["composer"];
    private static readonly string[] Lyricists = ["lyricist", "librettist"];
    private static readonly string[] Conductors = ["conductor"];
    private static readonly string[] Performers = ["instrument", "performer", "vocal"];
    private static readonly string[] Arrangers = ["arranger", "orchestrator", "instrument arranger", "vocal arranger"];
    private static readonly string[] Producers = ["producer"];
    private static readonly string[] Engineers = ["engineer", "recording", "audio", "sound", "mix"];

    /// <summary>The songs the rules come to, in their order and cut to their limit, each with the copy that plays it.</summary>
    /// <param name="seed">What deals <see cref="SmartSort.Random"/>: the same seed, the same order.</param>
    /// <param name="owner">Whose hearts, plays and tags the rules read; null reads nobody's.</param>
    internal static async Task<List<SmartSong>> SongsAsync(
        FonotecaDbContext db,
        SmartCriteria criteria,
        string seed,
        DateTimeOffset now,
        Guid? owner,
        CancellationToken cancellationToken)
    {
        var owned = await OwningAsync(db, owner, cancellationToken).ConfigureAwait(false);
        var stated = await CatalogueEndpoints.StatedGenresAsync(db, cancellationToken).ConfigureAwait(false);

        var composers = Asks(criteria.Rules, SmartField.Composer)
            ? await ComposersAsync(db, cancellationToken).ConfigureAwait(false)
            : Composing.None;

        var files = await db.MediaFiles
            .AsNoTracking()
            .Where(file => file.RecordingId != null)
            .Where(Predicate(criteria.Rules, now, stated, composers, owned))
            .Select(file => new
            {
                file.Id,
                file.RecordingId,
                file.Path,
                file.SizeBytes,
                file.Quality,
                file.Measurement,
                file.Integrity,
                file.Recording!.Title,
                TrackTitle = file.Track!.Title,
                TrackLength = file.Track!.Length,
                Artist = file.Recording.Credits
                    .OrderBy(credit => credit.Position)
                    .Select(credit => credit.CreditedAs ?? credit.Artist!.LatinName ?? credit.Artist!.Name)
                    .FirstOrDefault(),
                Album = file.ReleaseGroup == null ? null : file.ReleaseGroup.Title,
                Year = file.ReleaseGroup == null
                    ? null
                    : file.ReleaseGroup.FirstReleaseYear
                        ?? file.ReleaseGroup.Releases.Where(release => release.Status == "Official").Min(release => release.ReleasedYear)
                        ?? file.ReleaseGroup.Releases.Min(release => release.ReleasedYear),
                file.Recording.Duration,
                // As a song states them: the pressing's numbers, else the file's own tags'.
                Disc = (int?)file.Track!.DiscNumber ?? file.TagDiscNumber,
                Position = (int?)file.Track!.Position ?? file.TagTrackNumber,
            })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var songs = files
            .GroupBy(file => file.RecordingId!.Value)
            .Select(group =>
            {
                var copies = group.ToDictionary(file => file.Id);
                var best = PlaylistFile.Best(group.Select(file =>
                    new PlaylistCopy(file.Id, file.Path, file.SizeBytes, file.Quality, file.Measurement, file.Integrity)))!;
                var row = copies[best.Id];

                return new SmartSong(
                    group.Key,
                    best,
                    row.TrackTitle ?? row.Title,
                    row.Artist,
                    row.Album,
                    row.Year,
                    best.Quality?.Duration ?? row.TrackLength ?? row.Duration,
                    row.Disc,
                    row.Position,
                    // The millisecond the id was minted, which the song states as "created".
                    best.Id.Value.ToString("N")[..12]);
            })
            .ToList();

        var culture = CultureInfo.InvariantCulture.CompareInfo;
        var reverse = criteria.Reverse;
        var text = Known<string>((left, right) => culture.Compare(left, right, CompareOptions.IgnoreCase), reverse);
        var plain = Known<string>((left, right) => culture.Compare(left, right, CompareOptions.IgnoreCase), false);

        IOrderedEnumerable<SmartSong> ordered = Legacy(criteria) switch
        {
            SmartSort.Title => songs.OrderBy(song => song.Title, text),
            SmartSort.Artist => songs.OrderBy(song => song.Artist, text).ThenBy(song => song.Album, plain),
            SmartSort.Album => songs.OrderBy(song => song.Album, text),
            SmartSort.Year => songs.OrderBy(song => song.Year, Known<int?>((left, right) => left!.Value.CompareTo(right!.Value), reverse))
                .ThenBy(song => song.Album, plain),
            SmartSort.Length => songs.OrderBy(
                song => song.Duration is { } length ? (int?)Math.Round(length.TotalSeconds) : null,
                Known<int?>((left, right) => left!.Value.CompareTo(right!.Value), reverse)),
            SmartSort.Random => songs.OrderBy(song => Deal(seed, song.RecordingId), Comparer<byte[]>.Create(Bytes)),
            SmartSort.Added => reverse
                ? songs.OrderBy(song => song.Added, StringComparer.Ordinal)
                : songs.OrderByDescending(song => song.Added, StringComparer.Ordinal),
            _ => await ByFieldAsync(db, songs, criteria.SortField!.Value, reverse, owned, cancellationToken).ConfigureAwait(false),
        };

        var all = ordered
            .ThenBy(song => song.Album, plain)
            .ThenBy(song => song.Disc)
            .ThenBy(song => song.Position)
            .ThenBy(song => song.Copy.Id.Value.ToString("N"), StringComparer.Ordinal);

        return [.. criteria.Limit is { } limit ? all.Take(limit) : all];
    }

    /// <summary>One account's hearts, plays and tags, past the context's own filter: the playlist's owner, not whoever is asking.</summary>
    /// <param name="TagFamilies">Each of the account's tags with its own name and its ancestors', since a song under "Cool" in "Jazz" is a song tagged "Jazz".</param>
    internal sealed record Owned(
        IQueryable<Love> Loves,
        IQueryable<Play> Plays,
        IQueryable<SongTag> SongTags,
        IQueryable<Rating> Ratings,
        IReadOnlyDictionary<Guid, string[]> TagFamilies);

    /// <remarks>An owner of nobody is the empty id, which no account has.</remarks>
    internal static async Task<Owned> OwningAsync(FonotecaDbContext db, Guid? owner, CancellationToken cancellationToken)
    {
        var account = owner ?? Guid.Empty;

        var tags = await db.Tags
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(tag => tag.AccountId == account)
            .ToDictionaryAsync(tag => tag.Id, cancellationToken)
            .ConfigureAwait(false);

        return new Owned(
            db.Loves.IgnoreQueryFilters().Where(love => love.AccountId == account),
            db.Plays.IgnoreQueryFilters().Where(play => play.AccountId == account),
            db.SongTags.IgnoreQueryFilters().Where(songTag => songTag.Tag!.AccountId == account),
            db.Ratings.IgnoreQueryFilters().Where(rating => rating.AccountId == account),
            tags.ToDictionary(tag => tag.Key, tag => FamilyOf(tag.Value, tags)));
    }

    /// <remarks>A tag's parents are followed at most as far as there are tags, so a loop in the data ends.</remarks>
    private static string[] FamilyOf(Tag tag, Dictionary<Guid, Tag> tags)
    {
        var names = new List<string>();

        for (Tag? at = tag; at is not null && names.Count <= tags.Count; at = at.ParentId is { } parent ? tags.GetValueOrDefault(parent) : null)
        {
            names.Add(at.Name);
        }

        return [.. names];
    }

    /// <summary>Who a song names as composer, as its <c>contributors</c> and <c>displayComposer</c> state them.</summary>
    /// <param name="OnRecordings">The composers a recording's own links name.</param>
    /// <param name="OnWorks">The composers a work's own links name.</param>
    /// <param name="OfPieces">For a work with no composer of its own, the line of the piece it is part of.</param>
    internal sealed record Composing(
        ILookup<RecordingId, string> OnRecordings,
        ILookup<WorkId, string> OnWorks,
        IReadOnlyDictionary<WorkId, string> OfPieces)
    {
        internal static Composing None { get; } = new(
            Array.Empty<string>().ToLookup(_ => default(RecordingId)),
            Array.Empty<string>().ToLookup(_ => default(WorkId)),
            new Dictionary<WorkId, string>());
    }

    private static bool Asks(SmartRule rule, SmartField field) =>
        rule.Field == field || (rule.Rules?.Any(child => Asks(child, field)) ?? false);

    private static async Task<Composing> ComposersAsync(FonotecaDbContext db, CancellationToken cancellationToken)
    {
        var links = (await db.Contributions
                .AsNoTracking()
                .Where(link => link.Type == CatalogueEndpoints.ComposerLink)
                .OrderBy(link => link.Position)
                .Select(link => new { link.RecordingId, link.WorkId, link.ArtistMbid, link.Name })
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false))
            .Where(link => link.ArtistMbid is not { } mbid || !CatalogueEndpoints.Nobody.Contains(mbid))
            .ToList();

        var names = (await db.Artists
                .AsNoTracking()
                .Where(artist => artist.Mbid != null
                    && db.Contributions.Any(link => link.Type == CatalogueEndpoints.ComposerLink && link.ArtistMbid == artist.Mbid))
                .Select(artist => new { Mbid = artist.Mbid!.Value, Name = artist.LatinName ?? artist.Name })
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false))
            .DistinctBy(artist => artist.Mbid)
            .ToDictionary(artist => artist.Mbid, artist => artist.Name);

        string Shown(Mbid? mbid, string credited) =>
            mbid is { } id && names.TryGetValue(id, out var name) ? name : credited;

        var onWorks = links
            .Where(link => link.WorkId is not null)
            .ToLookup(link => link.WorkId!.Value, link => Shown(link.ArtistMbid, link.Name));

        var parents = await CatalogueEndpoints.WorkParentsAsync(db, cancellationToken).ConfigureAwait(false);
        var ofPieces = parents.Keys
            .Where(work => !onWorks.Contains(work))
            .Select(work => (Work: work, Piece: WorkTree.Top(work, parents)))
            .Where(part => onWorks.Contains(part.Piece))
            .ToDictionary(part => part.Work, part => string.Join(", ", onWorks[part.Piece].Distinct()));

        return new Composing(
            links
                .Where(link => link.RecordingId is not null)
                .ToLookup(link => link.RecordingId!.Value, link => Shown(link.ArtistMbid, link.Name)),
            onWorks,
            ofPieces);
    }

    /// <summary>A condition, or a group folded from its rules; an empty group matches every file.</summary>
    /// <param name="stated">The genre names the library states, which a genre condition is asked of (<see cref="Genre"/>).</param>
    internal static Expression<Func<MediaFile, bool>> Predicate(
        SmartRule rule,
        DateTimeOffset now,
        IReadOnlyCollection<string> stated,
        Composing composers,
        Owned owned)
    {
        if (rule.Rules is { } children)
        {
            var parts = children.Select(child => Predicate(child, now, stated, composers, owned)).ToList();

            if (parts.Count == 0) return file => true;

            return parts.Aggregate((left, right) => Combine(left, right, rule.Match == SmartMatch.Any));
        }

        var field = rule.Field!.Value;
        var op = rule.Operator!.Value;

        return SmartRules.KindOf(field) switch
        {
            SmartFieldKind.Text when field == SmartField.Genre && op is not (SmartOperator.IsEmpty or SmartOperator.IsNotEmpty) =>
                Genre(op, rule.Value?.Trim() ?? string.Empty, stated),
            SmartFieldKind.Text when field == SmartField.Composer => Composer(op, rule.Value?.Trim() ?? string.Empty, composers),
            SmartFieldKind.Text when field == SmartField.Tag => Tagged(op, rule.Value?.Trim() ?? string.Empty, owned),
            SmartFieldKind.Text when field == SmartField.Format => Format(op, rule.Value?.Trim() ?? string.Empty),
            SmartFieldKind.Text => Text(Sources(field, owned), op, rule.Value?.Trim() ?? string.Empty),
            SmartFieldKind.Number => Number(field, op, SmartRules.Number(rule.Value), SmartRules.Number(rule.To), owned),
            SmartFieldKind.Flag => Flag(field, op == SmartOperator.IsTrue, owned),
            _ => Dated(field, rule, now, owned),
        };
    }

    /// <summary>
    /// Where a text field's values come from: one column, or a list of them,
    /// and the separator where one column holds several joined.
    /// </summary>
    private sealed record Source(LambdaExpression Values, bool Many, string? Separator = null);

    private static Source One(Expression<Func<MediaFile, string?>> value, string? separator = null) => new(value, false, separator);

    private static Source Many(Expression<Func<MediaFile, IEnumerable<string?>>> values) => new(values, true);

    private static IReadOnlyList<Source> Sources(SmartField field, Owned owned) => field switch
    {
        SmartField.Title => [One(file => file.Track!.Title ?? file.Recording!.Title)],
        // The names a song's "artists" states: the recording's billing, else the pressing's, else the album's.
        SmartField.Artist =>
        [
            Many(file => file.Recording!.Credits.Select(credit => credit.Artist!.LatinName ?? credit.Artist!.Name)),
            Many(file => file.Release!.Credits
                .Where(credit => file.Recording!.Credits.Count == 0)
                .Select(credit => credit.Artist!.LatinName ?? credit.Artist!.Name)),
            Many(file => file.ReleaseGroup!.Credits
                .Where(credit => file.Recording!.Credits.Count == 0 && file.Release!.Credits.Count == 0)
                .Select(credit => credit.Artist!.LatinName ?? credit.Artist!.Name)),
        ],
        SmartField.AlbumArtist => [Many(file => file.ReleaseGroup!.Credits.Select(credit => credit.Artist!.LatinName ?? credit.Artist!.Name))],
        SmartField.Album => [One(file => file.ReleaseGroup!.Title)],
        SmartField.Work => [One(file => file.Recording!.Work!.Title), One(file => file.Recording!.Work!.Parent!.Title)],
        SmartField.Genre =>
        [
            One(
                file => file.ReleaseGroup != null && file.ReleaseGroup.Genres != null && file.ReleaseGroup.Genres != ""
                    ? file.ReleaseGroup.Genres
                    : file.Recording!.Genres,
                ", "),
        ],
        SmartField.Composer => Credited(Composers),
        SmartField.Lyricist => Credited(Lyricists),
        SmartField.Conductor => Credited(Conductors),
        SmartField.Performer => Credited(Performers),
        SmartField.Arranger => Credited(Arrangers),
        SmartField.Producer => Credited(Producers),
        SmartField.Engineer => Credited(Engineers),
        SmartField.Credited =>
        [
            .. Credited(null),
            Many(file => file.Recording!.Credits.Select(credit => credit.CreditedAs ?? credit.Artist!.LatinName ?? credit.Artist!.Name)),
            Many(file => file.Recording!.Credits.Select(credit => credit.Artist!.Name)),
        ],
        SmartField.Isrc => [One(file => file.Recording!.Isrcs, ", "), One(file => file.Recording!.Isrc)],
        SmartField.Lyrics => [One(file => file.Recording!.Lyrics!.Plain)],
        SmartField.TimedLyrics => [One(file => file.Recording!.Lyrics!.Synced)],
        SmartField.Composed =>
        [
            One(file => file.Recording!.Work!.ComposedBegin),
            One(file => file.Recording!.Work!.ComposedEnd),
            One(file => file.Recording!.Work!.Parent!.ComposedBegin),
            One(file => file.Recording!.Work!.Parent!.ComposedEnd),
        ],
        SmartField.Tag =>
        [
            Many(file => owned.SongTags
                .Where(songTag => (file.RecordingId != null && songTag.RecordingId == file.RecordingId) || songTag.MediaFileId == file.Id)
                .Select(songTag => songTag.Tag!.Name)),
        ],
        SmartField.WorkKey => [One(file => file.Recording!.Work!.Key), One(file => file.Recording!.Work!.Parent!.Key)],
        SmartField.WorkType => [One(file => file.Recording!.Work!.Type), One(file => file.Recording!.Work!.Parent!.Type)],
        SmartField.WorkLanguage =>
        [
            One(file => file.Recording!.Work!.Languages, ", "),
            One(file => file.Recording!.Work!.Parent!.Languages, ", "),
        ],
        SmartField.AlbumType => [One(file => file.ReleaseGroup!.PrimaryType), One(file => file.ReleaseGroup!.SecondaryTypes, ", ")],
        SmartField.Label => [One(file => file.Release!.Label)],
        SmartField.ReleaseCountry => [One(file => file.Release!.Country)],
        SmartField.MediumFormat => [One(file => file.Release!.MediumFormats, "+")],
        SmartField.Barcode => [One(file => file.Release!.Barcode)],
        SmartField.CatalogNumber => [One(file => file.Release!.CatalogNumber)],
        SmartField.ReleaseStatus => [One(file => file.Release!.Status)],
        SmartField.Edition => [One(file => file.Release!.Disambiguation)],
        SmartField.ArtistCountry =>
        [
            Many(file => file.Recording!.Credits.Select(credit => credit.Artist!.Country)),
            Many(file => file.ReleaseGroup!.Credits.Select(credit => credit.Artist!.Country)),
        ],
        SmartField.ArtistType =>
        [
            Many(file => file.Recording!.Credits.Select(credit => credit.Artist!.Type)),
            Many(file => file.ReleaseGroup!.Credits.Select(credit => credit.Artist!.Type)),
        ],
        SmartField.ArtistGender =>
        [
            Many(file => file.Recording!.Credits.Select(credit => credit.Artist!.Gender)),
            Many(file => file.ReleaseGroup!.Credits.Select(credit => credit.Artist!.Gender)),
        ],
        SmartField.ArtistSortName =>
        [
            Many(file => file.Recording!.Credits.Select(credit => credit.Artist!.SortName)),
            Many(file => file.ReleaseGroup!.Credits.Select(credit => credit.Artist!.SortName)),
        ],
        SmartField.ArtistDisambiguation =>
        [
            Many(file => file.Recording!.Credits.Select(credit => credit.Artist!.Disambiguation)),
            Many(file => file.ReleaseGroup!.Credits.Select(credit => credit.Artist!.Disambiguation)),
        ],
        SmartField.Key => [One(file => file.TempoAndKey!.Key), One(file => file.TempoAndKey!.Key + " " + file.TempoAndKey.Scale)],
        SmartField.Path => [One(file => file.Path)],
        SmartField.Codec => [One(file => file.Quality!.Codec)],

        // Only for ordering: a condition on the format is Format(), which asks the extension.
        SmartField.Format => [One(file => file.Quality!.Codec)],
        _ => throw new ArgumentOutOfRangeException(nameof(field), field, "Not a text field."),
    };

    /// <summary>The people credited on the song, its work and the work's parent, in these roles; every role where null.</summary>
    private static IReadOnlyList<Source> Credited(string[]? roles) =>
        roles is null
            ?
            [
                Many(file => file.Recording!.Contributions.Select(credit => credit.Name)),
                Many(file => file.Recording!.Work!.Contributions.Select(credit => credit.Name)),
                Many(file => file.Recording!.Work!.Parent!.Contributions.Select(credit => credit.Name)),
            ]
            :
            [
                Many(file => file.Recording!.Contributions.Where(credit => roles.Contains(credit.Type)).Select(credit => credit.Name)),
                Many(file => file.Recording!.Work!.Contributions.Where(credit => roles.Contains(credit.Type)).Select(credit => credit.Name)),
                Many(file => file.Recording!.Work!.Parent!.Contributions.Where(credit => roles.Contains(credit.Type)).Select(credit => credit.Name)),
            ];

    /// <remarks>
    /// Matched with <c>ILIKE</c>, its wildcards escaped, over the value or ""
    /// — never over null, whose <c>NOT</c> is null too and would drop a song
    /// with no genre from "genre is not jazz". Where one column holds several
    /// values, each is a word between separators: "is Live" is not "is
    /// Live Album".
    /// </remarks>
    private static Expression<Func<MediaFile, bool>> Text(IReadOnlyList<Source> sources, SmartOperator op, string value)
    {
        var file = Expression.Parameter(typeof(MediaFile), "file");
        var escaped = Escape(value);

        if (op is SmartOperator.IsEmpty or SmartOperator.IsNotEmpty)
        {
            Expression<Func<string?, bool>> filled = text => text != null && text != "";
            var any = sources.Select(source => Test(source, file, (_, text) => Bind(filled, text))).Aggregate(Expression.OrElse);

            return Expression.Lambda<Func<MediaFile, bool>>(op == SmartOperator.IsNotEmpty ? any : Expression.Not(any), file);
        }

        var positive = op is SmartOperator.IsNot ? SmartOperator.Is
            : op is SmartOperator.DoesNotContain ? SmartOperator.Contains
            : op;

        var matched = sources
            .Select(source => Test(source, file, (separator, text) =>
            {
                var (subject, pattern) = Pattern(positive, separator, escaped, text);
                return Expression.Call(
                    typeof(NpgsqlDbFunctionsExtensions),
                    nameof(NpgsqlDbFunctionsExtensions.ILike),
                    null,
                    Expression.Property(null, typeof(EF), nameof(EF.Functions)),
                    subject,
                    Expression.Constant(pattern),
                    Expression.Constant("\\"));
            }))
            .Aggregate(Expression.OrElse);

        return Expression.Lambda<Func<MediaFile, bool>>(
            op is SmartOperator.IsNot or SmartOperator.DoesNotContain ? Expression.Not(matched) : matched,
            file);
    }

    /// <summary>
    /// A composer condition, asked of the names a song states: its recording's
    /// and work's links, and only where neither names one, the piece's line.
    /// </summary>
    private static Expression<Func<MediaFile, bool>> Composer(SmartOperator op, string value, Composing composers)
    {
        var positive = Positive(op);
        Func<string, bool> answers = op is SmartOperator.IsEmpty or SmartOperator.IsNotEmpty
            ? _ => true
            : name => Answers(positive, name, value);

        var recordings = composers.OnRecordings.Where(song => song.Any(answers)).Select(song => song.Key).ToList();
        var works = composers.OnWorks.Where(work => work.Any(answers)).Select(work => work.Key).ToList();
        var parts = composers.OfPieces.Where(part => answers(part.Value)).Select(part => part.Key).ToList();
        var composed = composers.OnRecordings.Select(song => song.Key).ToList();

        Expression<Func<MediaFile, bool>> matched = file =>
            recordings.Contains(file.RecordingId!.Value)
            || (file.Recording!.WorkId != null && works.Contains(file.Recording.WorkId.Value))
            || (file.Recording!.WorkId != null && parts.Contains(file.Recording.WorkId.Value) && !composed.Contains(file.RecordingId!.Value));

        return Negated(op) || op == SmartOperator.IsEmpty
            ? Expression.Lambda<Func<MediaFile, bool>>(Expression.Not(matched.Body), matched.Parameters)
            : matched;
    }

    /// <summary>A tag condition: the song carries a tag whose own name or an ancestor's answers it.</summary>
    private static Expression<Func<MediaFile, bool>> Tagged(SmartOperator op, string value, Owned owned)
    {
        if (op is SmartOperator.IsEmpty or SmartOperator.IsNotEmpty)
        {
            Expression<Func<MediaFile, bool>> any = file => owned.SongTags.Any(songTag =>
                (file.RecordingId != null && songTag.RecordingId == file.RecordingId) || songTag.MediaFileId == file.Id);

            return op == SmartOperator.IsNotEmpty ? any : Expression.Lambda<Func<MediaFile, bool>>(Expression.Not(any.Body), any.Parameters);
        }

        var positive = Positive(op);

        var tags = owned.TagFamilies
            .Where(family => family.Value.Any(name => Answers(positive, name, value)))
            .Select(family => family.Key)
            .ToArray();

        Expression<Func<MediaFile, bool>> matched = file => owned.SongTags.Any(songTag =>
            tags.Contains(songTag.TagId)
            && ((file.RecordingId != null && songTag.RecordingId == file.RecordingId) || songTag.MediaFileId == file.Id));

        return Negated(op) ? Expression.Lambda<Func<MediaFile, bool>>(Expression.Not(matched.Body), matched.Parameters) : matched;
    }

    /// <summary>
    /// A format condition, asked of the extension: the library's few known
    /// extensions that answer it, each a path ending in it.
    /// </summary>
    private static Expression<Func<MediaFile, bool>> Format(SmartOperator op, string value)
    {
        if (op is SmartOperator.IsEmpty or SmartOperator.IsNotEmpty)
        {
            return op == SmartOperator.IsNotEmpty ? file => true : file => false;
        }

        var positive = Positive(op);

        var patterns = AudioFormats.Extensions
            .Where(extension => Answers(positive, extension, value))
            .Select(extension => "%." + Escape(extension))
            .ToArray();

        Expression<Func<MediaFile, bool>> matched = file => patterns.Any(pattern => EF.Functions.ILike(file.Path, pattern));

        return Negated(op) ? Expression.Lambda<Func<MediaFile, bool>>(Expression.Not(matched.Body), matched.Parameters) : matched;
    }

    private static SmartOperator Positive(SmartOperator op) =>
        op is SmartOperator.IsNot ? SmartOperator.Is
        : op is SmartOperator.DoesNotContain ? SmartOperator.Contains
        : op;

    private static bool Negated(SmartOperator op) => op is SmartOperator.IsNot or SmartOperator.DoesNotContain;

    private static bool Answers(SmartOperator positive, string text, string value) => positive switch
    {
        SmartOperator.Is => text.Equals(value, StringComparison.OrdinalIgnoreCase),
        SmartOperator.StartsWith => text.StartsWith(value, StringComparison.OrdinalIgnoreCase),
        SmartOperator.EndsWith => text.EndsWith(value, StringComparison.OrdinalIgnoreCase),
        _ => text.Contains(value, StringComparison.OrdinalIgnoreCase),
    };

    /// <summary>
    /// A genre condition, asked of the genres a file carries (<see cref="Genres"/>)
    /// while the catalogue stores MusicBrainz's.
    /// </summary>
    /// <remarks>
    /// The library states few names, so which of them carry a matching genre is
    /// worked out here, and SQL asks only whether the file's stored list holds
    /// one of those whole. "Blues" therefore matches a file stating "chicago
    /// blues", and "Other" one stating a name the tree has not placed. A value
    /// in MusicBrainz's words is folded first, as the files' genres are.
    /// </remarks>
    private static Expression<Func<MediaFile, bool>> Genre(SmartOperator op, string value, IReadOnlyCollection<string> stated)
    {
        if (Genres.Of(value) is var folded && folded != Genres.Other) value = folded;

        var positive = op is SmartOperator.IsNot ? SmartOperator.Is
            : op is SmartOperator.DoesNotContain ? SmartOperator.Contains
            : op;

        var patterns = Genres
            .Stating(stated, genre => positive switch
            {
                SmartOperator.Is => genre.Equals(value, StringComparison.OrdinalIgnoreCase),
                SmartOperator.StartsWith => genre.StartsWith(value, StringComparison.OrdinalIgnoreCase),
                SmartOperator.EndsWith => genre.EndsWith(value, StringComparison.OrdinalIgnoreCase),
                _ => genre.Contains(value, StringComparison.OrdinalIgnoreCase),
            })
            .Select(name => $"%, {Escape(name)}, %")
            .ToArray();

        Expression<Func<MediaFile, bool>> matched = file => patterns.Any(pattern => EF.Functions.ILike(
            ", "
                + ((file.ReleaseGroup != null && file.ReleaseGroup.Genres != null && file.ReleaseGroup.Genres != ""
                    ? file.ReleaseGroup.Genres
                    : file.Recording!.Genres) ?? string.Empty)
                + ", ",
            pattern));

        return op is SmartOperator.IsNot or SmartOperator.DoesNotContain
            ? Expression.Lambda<Func<MediaFile, bool>>(Expression.Not(matched.Body), matched.Parameters)
            : matched;
    }

    /// <summary>What a test of one source's text says of the file: of the value, or of any of the values.</summary>
    private static Expression Test(Source source, ParameterExpression file, Func<string?, Expression, Expression> test)
    {
        var values = Rebind(source.Values.Parameters[0], file, source.Values.Body);

        if (!source.Many) return test(source.Separator, values);

        var text = Expression.Parameter(typeof(string), "text");
        var predicate = Expression.Lambda<Func<string?, bool>>(test(source.Separator, text), text);

        return Expression.Call(typeof(Enumerable), nameof(Enumerable.Any), [typeof(string)], values, predicate);
    }

    /// <summary>The string <c>ILIKE</c> is asked of, and the pattern; with a separator, each value between two.</summary>
    private static (Expression Subject, string Pattern) Pattern(SmartOperator op, string? separator, string escaped, Expression text)
    {
        var coalesced = Expression.Coalesce(text, Expression.Constant(string.Empty));

        if (separator is null || op == SmartOperator.Contains)
        {
            return (coalesced, op switch
            {
                SmartOperator.Is => escaped,
                SmartOperator.StartsWith => escaped + "%",
                SmartOperator.EndsWith => "%" + escaped,
                _ => "%" + escaped + "%",
            });
        }

        var gap = Escape(separator);
        var concat = typeof(string).GetMethod(nameof(string.Concat), [typeof(string), typeof(string), typeof(string)])!;
        var wrapped = Expression.Call(concat, Expression.Constant(separator), coalesced, Expression.Constant(separator));

        return (wrapped, op switch
        {
            SmartOperator.Is => $"%{gap}{escaped}{gap}%",
            SmartOperator.StartsWith => $"%{gap}{escaped}%",
            _ => $"%{escaped}{gap}%",
        });
    }

    private static Expression<Func<MediaFile, bool>> Number(SmartField field, SmartOperator op, double? value, double? to, Owned owned)
    {
        if (field is SmartField.ArtistBeganYear or SmartField.ArtistEndedYear)
        {
            return CompareAny(ArtistYears(field), op, Whole(value), Whole(to));
        }

        var column = Column(field, owned);

        return Compare(column.Value, op, column.Scale(value), column.Scale(to));

        static int? Whole(double? number) => number is { } n ? (int)Math.Round(n) : null;
    }

    /// <summary>A number field's column read as a double, and the units a typed number is in.</summary>
    /// <param name="Unit">How many of the column's units one of the typed number's is: kHz against Hz.</param>
    /// <param name="Whole">The column counts whole units, so a typed number is rounded to one.</param>
    private sealed record NumberColumn(Expression<Func<MediaFile, double?>> Value, double Unit = 1, bool Whole = false)
    {
        internal double? Scale(double? typed) => typed is { } number
            ? Whole ? Math.Round(number * Unit) : number * Unit
            : null;
    }

    /// <remarks>
    /// Not the artists' years, which are not one column. Length, bit rate and
    /// tempo are read in the whole units a song states them in.
    /// </remarks>
    private static NumberColumn Column(SmartField field, Owned owned) => field switch
    {
        SmartField.Year => new(
            file => (double?)(file.ReleaseGroup == null
                ? null
                : file.ReleaseGroup.FirstReleaseYear
                    ?? file.ReleaseGroup.Releases.Where(release => release.Status == "Official").Min(release => release.ReleasedYear)
                    ?? file.ReleaseGroup.Releases.Min(release => release.ReleasedYear)),
            Whole: true),
        SmartField.Length => new(
            file => (double?)Math.Round((file.Quality!.Duration ?? file.Track!.Length ?? file.Recording!.Duration)!.Value.TotalSeconds),
            Whole: true),
        SmartField.PressingYear => new(file => (double?)file.Release!.ReleasedYear, Whole: true),
        SmartField.BitDepth => new(
            file => (double?)(file.Quality!.IsLossless && file.Measurement!.EffectiveBitDepth > 0 && file.Measurement.EffectiveBitDepth < file.Quality.BitDepth
                ? file.Measurement.EffectiveBitDepth
                : file.Quality!.BitDepth),
            Whole: true),
        SmartField.SampleRate => new(file => (double?)file.Quality!.SampleRateHz, 1000, Whole: true),
        SmartField.Bitrate => new(file => (double?)(file.Quality!.BitrateBps / 1000), Whole: true),
        SmartField.Channels => new(file => (double?)file.Quality!.Channels, Whole: true),
        SmartField.DynamicRange => new(file => (double?)file.Measurement!.DynamicRange),
        SmartField.Loudness => new(file => (double?)file.Measurement!.IntegratedLufs),
        SmartField.LoudnessRange => new(file => (double?)file.Measurement!.LoudnessRangeLu),
        SmartField.TruePeak => new(file => (double?)file.Measurement!.TruePeakDbtp),
        SmartField.SamplePeak => new(file => (double?)file.Measurement!.SamplePeakDbfs),
        SmartField.LeadingSilence => new(file => (double?)file.Measurement!.LeadingSilenceSeconds),
        SmartField.TrailingSilence => new(file => (double?)file.Measurement!.TrailingSilenceSeconds),
        // Halves go up, as TempoAndKey.TagBpm rounds a tempo.
        SmartField.Bpm => new(
            file => file.TempoAndKey != null && file.TempoAndKey.Bpm > 0 && file.TempoAndKey.BpmConfidence >= TempoAndKey.MinimumBpmConfidence
                ? (double?)Math.Floor(file.TempoAndKey.Bpm + 0.5)
                : null,
            Whole: true),
        SmartField.FileSize => new(file => (double?)file.SizeBytes, 1_000_000, Whole: true),
        SmartField.DiscNumber => new(file => (double?)file.Track!.DiscNumber, Whole: true),
        SmartField.TrackNumber => new(file => (double?)file.Track!.Position, Whole: true),
        SmartField.TrackCount => new(file => (double?)file.Release!.TrackCount, Whole: true),
        SmartField.DiscCount => new(file => (double?)file.Release!.DiscCount, Whole: true),
        SmartField.PressingMonth => new(file => (double?)file.Release!.ReleasedMonth, Whole: true),
        SmartField.PressingDay => new(file => (double?)file.Release!.ReleasedDay, Whole: true),
        SmartField.FileDiscNumber => new(file => (double?)file.TagDiscNumber, Whole: true),
        SmartField.FileTrackNumber => new(file => (double?)file.TagTrackNumber, Whole: true),
        SmartField.Rating => new(
            file => (double?)(owned.Ratings
                .Where(rating => (file.RecordingId != null && rating.RecordingId == file.RecordingId) || rating.MediaFileId == file.Id)
                .Max(rating => (int?)rating.Value) ?? 0),
            Whole: true),
        SmartField.Plays => new(
            file => (double?)owned.Plays.Count(play => file.RecordingId != null
                && (play.MediaFile != null ? play.MediaFile.RecordingId : play.RecordingId) == file.RecordingId),
            Whole: true),
        _ => throw new ArgumentOutOfRangeException(nameof(field), field, "Not a number column."),
    };

    /// <summary>Every year an artist billed on the song or its album began or ended in.</summary>
    private static Expression<Func<MediaFile, IEnumerable<int?>>> ArtistYears(SmartField field) =>
        field == SmartField.ArtistBeganYear
            ? file => file.Recording!.Credits.Select(credit => credit.Artist!.BeganYear)
                .Concat(file.ReleaseGroup!.Credits.Select(credit => credit.Artist!.BeganYear))
            : file => file.Recording!.Credits.Select(credit => credit.Artist!.EndedYear)
                .Concat(file.ReleaseGroup!.Credits.Select(credit => credit.Artist!.EndedYear));

    /// <summary>A comparison of a nullable column; a missing value matches nothing but "is not" and "is unknown".</summary>
    private static Expression<Func<MediaFile, bool>> Compare<T>(
        Expression<Func<MediaFile, T?>> column,
        SmartOperator op,
        T? value,
        T? to)
        where T : struct
    {
        return Expression.Lambda<Func<MediaFile, bool>>(Test(column.Body, op, value, to), column.Parameters[0]);
    }

    /// <summary>A comparison of every value a file has, such as its billed artists': true where any one answers.</summary>
    private static Expression<Func<MediaFile, bool>> CompareAny<T>(
        Expression<Func<MediaFile, IEnumerable<T?>>> values,
        SmartOperator op,
        T? value,
        T? to)
        where T : struct
    {
        var each = Expression.Parameter(typeof(T?), "each");
        var predicate = Expression.Lambda<Func<T?, bool>>(Test(each, op, value, to), each);
        var any = Expression.Call(typeof(Enumerable), nameof(Enumerable.Any), [typeof(T?)], values.Body, predicate);

        return Expression.Lambda<Func<MediaFile, bool>>(any, values.Parameters[0]);
    }

    private static BinaryExpression Test<T>(Expression body, SmartOperator op, T? value, T? to)
        where T : struct
    {
        var low = Expression.Constant(value, typeof(T?));

        return op switch
        {
            SmartOperator.IsEmpty => Expression.Equal(body, Expression.Constant(null, typeof(T?))),
            SmartOperator.IsNotEmpty => Expression.NotEqual(body, Expression.Constant(null, typeof(T?))),
            SmartOperator.Is => Expression.Equal(body, low),
            SmartOperator.IsNot => Expression.NotEqual(body, low),
            SmartOperator.AtLeast => Expression.GreaterThanOrEqual(body, low),
            SmartOperator.AtMost => Expression.LessThanOrEqual(body, low),
            SmartOperator.GreaterThan => Expression.GreaterThan(body, low),
            SmartOperator.LessThan => Expression.LessThan(body, low),
            _ => Expression.AndAlso(
                Expression.GreaterThanOrEqual(body, Expression.Constant(Min(value, to), typeof(T?))),
                Expression.LessThanOrEqual(body, Expression.Constant(Max(value, to), typeof(T?)))),
        };

        static T? Min(T? left, T? right) => Comparer<T?>.Default.Compare(left, right) <= 0 ? left : right;

        static T? Max(T? left, T? right) => Comparer<T?>.Default.Compare(left, right) <= 0 ? right : left;
    }

    private static Expression<Func<MediaFile, bool>> Flag(SmartField field, bool wanted, Owned owned)
    {
        Expression<Func<MediaFile, bool>> test = field switch
        {
            SmartField.Lossless => wanted
                ? file => file.Quality != null && file.Quality.IsLossless
                : file => file.Quality != null && !file.Quality.IsLossless,
            SmartField.HiRes => file => file.Quality != null
                && file.Quality.IsLossless
                && ((file.Measurement != null && file.Measurement.EffectiveBitDepth > 0 && file.Measurement.EffectiveBitDepth < file.Quality.BitDepth
                        ? file.Measurement.EffectiveBitDepth
                        : file.Quality.BitDepth) > 16
                    || file.Quality.SampleRateHz > 48_000),
            SmartField.Followed => file => file.Recording!.Credits.Any(credit => credit.Artist!.Followed)
                || file.ReleaseGroup!.Credits.Any(credit => credit.Artist!.Followed),
            SmartField.Clipped => wanted
                ? file => file.Measurement != null && file.Measurement.SamplePeakDbfs != null
                    && (file.Measurement.SamplePeakDbfs > 0.01
                        || (file.Measurement.SamplePeakDbfs >= -0.01 && file.Measurement.PeakCount >= 8))
                : file => file.Measurement != null && file.Measurement.SamplePeakDbfs != null
                    && !(file.Measurement.SamplePeakDbfs > 0.01
                        || (file.Measurement.SamplePeakDbfs >= -0.01 && file.Measurement.PeakCount >= 8)),
            SmartField.Loved => file => owned.Loves.Any(love =>
                (file.RecordingId != null && love.RecordingId == file.RecordingId) || love.MediaFileId == file.Id),
            SmartField.AlbumLoved => file => file.ReleaseGroupId != null
                && owned.Loves.Any(love => love.ReleaseGroupId == file.ReleaseGroupId),
            SmartField.ArtistLoved => file => owned.Loves.Any(love =>
                file.Recording!.Credits.Any(credit => credit.ArtistId == love.ArtistId)
                || file.ReleaseGroup!.Credits.Any(credit => credit.ArtistId == love.ArtistId)),
            SmartField.WorkLoved => file => file.Recording!.WorkId != null
                && owned.Loves.Any(love => love.WorkId == file.Recording.WorkId
                    || (file.Recording.Work!.ParentId != null && love.WorkId == file.Recording.Work.ParentId)),
            SmartField.Instrumental => file => file.Recording!.Lyrics != null && file.Recording.Lyrics.Instrumental,
            SmartField.Monitored => file => file.ReleaseGroup != null && file.ReleaseGroup.Monitored,
            SmartField.ArtistEnded => file => file.Recording!.Credits.Any(credit => credit.Artist!.Ended)
                || file.ReleaseGroup!.Credits.Any(credit => credit.Artist!.Ended),
            SmartField.Damaged => file => file.Integrity == IntegrityState.Corrupt
                || file.Integrity == IntegrityState.Truncated
                || file.Integrity == IntegrityState.Unreadable,
            _ => throw new ArgumentOutOfRangeException(nameof(field), field, "Not a flag."),
        };

        // These answer both ways themselves, since an unprobed or unmeasured file is neither.
        return wanted || field is SmartField.Lossless or SmartField.Clipped
            ? test
            : Expression.Lambda<Func<MediaFile, bool>>(Expression.Not(test.Body), test.Parameters);
    }

    /// <summary>A date condition: a span back from now, a day to be before or after, or whether there is a date at all.</summary>
    private static Expression<Func<MediaFile, bool>> Dated(SmartField field, SmartRule rule, DateTimeOffset now, Owned owned)
    {
        var op = rule.Operator!.Value;

        return op switch
        {
            SmartOperator.InTheLast or SmartOperator.NotInTheLast => Since(field, op, Back(rule, now), owned),
            SmartOperator.Before => Cut(field, StartOf(SmartRules.Day(rule.Value)!.Value), after: false, owned),
            SmartOperator.After => Cut(field, StartOf(SmartRules.Day(rule.Value)!.Value.AddDays(1)), after: true, owned),
            _ => Known(field, op == SmartOperator.IsNotEmpty, owned),
        };
    }

    /// <summary>Where "in the last" starts: calendar months and years clamp to a shorter month's last day.</summary>
    private static DateTimeOffset Back(SmartRule rule, DateTimeOffset now)
    {
        var amount = (int)SmartRules.Number(rule.Value)!.Value;

        return (rule.Unit ?? SmartDateUnit.Days) switch
        {
            SmartDateUnit.Weeks => now.AddDays(-7 * amount),
            SmartDateUnit.Months => now.AddMonths(-amount),
            SmartDateUnit.Years => now.AddYears(-amount),
            _ => now.AddDays(-amount),
        };
    }

    /// <summary>The start of a day in the server's time zone.</summary>
    private static DateTimeOffset StartOf(DateOnly day) =>
        new(TimeZoneInfo.ConvertTimeToUtc(day.ToDateTime(TimeOnly.MinValue), TimeZoneInfo.Local), TimeSpan.Zero);

    private static Expression<Func<MediaFile, bool>> Since(SmartField field, SmartOperator op, DateTimeOffset since, Owned owned)
    {
        if (field == SmartField.Added) return Added(op, since);

        Expression<Func<MediaFile, bool>> within = field switch
        {
            SmartField.Modified => file => file.LastModifiedUtc >= since,
            SmartField.LovedWhen => file => owned.Loves.Any(love => love.LovedUtc >= since
                && ((file.RecordingId != null && love.RecordingId == file.RecordingId) || love.MediaFileId == file.Id)),
            SmartField.Played => file => owned.Plays.Any(play => play.PlayedUtc >= since
                && file.RecordingId != null
                && (play.MediaFile != null ? play.MediaFile.RecordingId : play.RecordingId) == file.RecordingId),
            _ => throw new ArgumentOutOfRangeException(nameof(field), field, "Not a date field."),
        };

        return op == SmartOperator.InTheLast
            ? within
            : Expression.Lambda<Func<MediaFile, bool>>(Expression.Not(within.Body), within.Parameters);
    }

    /// <remarks>
    /// Judged on the latest moment the owner has: the last play, the last
    /// heart. A file with none is neither before nor after anything.
    /// </remarks>
    private static Expression<Func<MediaFile, bool>> Cut(SmartField field, DateTimeOffset moment, bool after, Owned owned)
    {
        if (field == SmartField.Added)
        {
            var edge = new MediaFileId(Earliest(moment));

            return after
                ? file => EF.Functions.GreaterThanOrEqual(ValueTuple.Create(file.Id), ValueTuple.Create(edge))
                : file => EF.Functions.LessThan(ValueTuple.Create(file.Id), ValueTuple.Create(edge));
        }

        var key = DateKey(field, owned);
        var body = after
            ? Expression.GreaterThanOrEqual(key.Body, Expression.Constant(moment, typeof(DateTimeOffset?)))
            : Expression.LessThan(key.Body, Expression.Constant(moment, typeof(DateTimeOffset?)));

        return Expression.Lambda<Func<MediaFile, bool>>(body, key.Parameters);
    }

    /// <summary>Whether the file has a date in the field at all: every file has been added, so "never added" is none.</summary>
    private static Expression<Func<MediaFile, bool>> Known(SmartField field, bool wanted, Owned owned)
    {
        if (field == SmartField.Added) return file => wanted;

        var key = DateKey(field, owned);
        var body = wanted
            ? Expression.NotEqual(key.Body, Expression.Constant(null, typeof(DateTimeOffset?)))
            : Expression.Equal(key.Body, Expression.Constant(null, typeof(DateTimeOffset?)));

        return Expression.Lambda<Func<MediaFile, bool>>(body, key.Parameters);
    }

    /// <remarks>
    /// A file's id is a UUIDv7 minted when the scan first saw it, so "added
    /// since" is "id at least" the smallest v7 of that millisecond — compared
    /// as a row, the one way Npgsql compares a uuid by order.
    /// </remarks>
    private static Expression<Func<MediaFile, bool>> Added(SmartOperator op, DateTimeOffset since)
    {
        var edge = new MediaFileId(Earliest(since));

        return op == SmartOperator.InTheLast
            ? file => EF.Functions.GreaterThanOrEqual(ValueTuple.Create(file.Id), ValueTuple.Create(edge))
            : file => EF.Functions.LessThan(ValueTuple.Create(file.Id), ValueTuple.Create(edge));
    }

    /// <summary>The lowest UUIDv7 of a millisecond: its timestamp, every other bit clear.</summary>
    internal static Guid Earliest(DateTimeOffset moment)
    {
        Span<byte> bytes = stackalloc byte[16];
        Span<byte> milliseconds = stackalloc byte[8];

        BinaryPrimitives.WriteInt64BigEndian(milliseconds, moment.ToUnixTimeMilliseconds());
        milliseconds[2..].CopyTo(bytes);

        return new Guid(bytes, bigEndian: true);
    }

    private static Expression<Func<MediaFile, bool>> Combine(
        Expression<Func<MediaFile, bool>> left,
        Expression<Func<MediaFile, bool>> right,
        bool any)
    {
        var file = left.Parameters[0];
        var body = Rebind(right.Parameters[0], file, right.Body);

        return Expression.Lambda<Func<MediaFile, bool>>(any ? Expression.OrElse(left.Body, body) : Expression.AndAlso(left.Body, body), file);
    }

    private static Expression Bind(Expression<Func<string?, bool>> test, Expression text) =>
        Rebind(test.Parameters[0], text, test.Body);

    private static Expression Rebind(ParameterExpression from, Expression to, Expression body) =>
        new Replace(from, to).Visit(body);

    private sealed class Replace(ParameterExpression from, Expression to) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) => node == from ? to : node;
    }

    private static string Escape(string value) => value
        .Replace("\\", "\\\\", StringComparison.Ordinal)
        .Replace("%", "\\%", StringComparison.Ordinal)
        .Replace("_", "\\_", StringComparison.Ordinal);

    /// <summary>Known values in order, turned round where asked; unknown last either way round.</summary>
    private static Comparer<T?> Known<T>(Func<T, T, int> compare, bool reverse) =>
        Comparer<T?>.Create((left, right) =>
            left is null ? (right is null ? 0 : 1)
            : right is null ? -1
            : reverse ? compare(right, left) : compare(left, right));

    /// <summary>A song's place in the shuffle: a hash of the seed and the recording, the same every time it is asked.</summary>
    private static byte[] Deal(string seed, RecordingId recording) =>
        SHA256.HashData(Encoding.UTF8.GetBytes(seed + recording.Value.ToString("N")));

    private static int Bytes(byte[]? left, byte[]? right) => left.AsSpan().SequenceCompareTo(right);
}

/// <summary>One song a smart playlist holds: the copy that plays it, and what it is ordered by.</summary>
/// <param name="Added">When the scan first saw the copy that plays it: its id's millisecond, as hex that orders by time.</param>
internal sealed record SmartSong(
    RecordingId RecordingId,
    PlaylistCopy Copy,
    string Title,
    string? Artist,
    string? Album,
    int? Year,
    TimeSpan? Duration,
    int? Disc,
    int? Position,
    string Added);
