using Fonoteca.Domain.Abstractions;
using Fonoteca.Domain.Catalogue;
using MetaBrainz.MusicBrainz;
using MetaBrainz.MusicBrainz.Interfaces.Entities;
using MetaBrainz.MusicBrainz.Interfaces.Searches;

namespace Fonoteca.Providers.MusicBrainz;

/// <summary>
/// MusicBrainz's web service entities, flattened to what the catalogue needs.
/// </summary>
/// <remarks>
/// The whole reason <c>MetaBrainz.MusicBrainz</c> does not appear anywhere else
/// in this solution. Its interfaces are a faithful model of WS/2 — forty-odd
/// entity types, every relationship in both directions — and letting them past
/// this file would mean the catalogue's shape was decided by an HTTP API's
/// serialisation format.
///
/// Everything here is a pure function of its input, so it is testable against a
/// recorded response with no network at all, which is what
/// <c>MusicBrainzCatalogueTests</c> does.
/// </remarks>
internal static class MusicBrainzMapper
{
    public static MusicBrainzRecording ToRecording(IRecording source)
    {
        // MusicBrainz allows a recording to be a performance of more than one
        // work — a medley, a segue, or a wrong link beside the right one. One
        // is taken and the rest dropped, because the catalogue's
        // Recording.WorkId is a single link and inventing a second one here
        // would be modelling the exception before anything asks about it.
        var performance = PerformedWork(source.Title, source.Relationships);

        return new MusicBrainzRecording(
            Id: new Mbid(source.Id),
            Title: source.Title ?? string.Empty,
            Disambiguation: NullIfBlank(source.Disambiguation),
            Length: source.Length,
            Credits: ToCredits(source.ArtistCredit),
            Isrcs: source.Isrcs ?? [],
            Appearances: ToAppearances(source),
            Relations: ToRelations(source.Relationships),
            WorkId: performance is null ? null : new Mbid(performance.Id),
            WorkTitle: NullIfBlank(performance?.Title),
            Genres: ToGenres(source.Genres),
            Sessions: ToSessions(source.Relationships));
    }

    public static MusicBrainzWork ToWork(IWork source)
    {
        var parent = ParentWork(source.Relationships);
        var parts = (source.Relationships ?? [])
            .Where(relationship => relationship.Work is not null
                && string.Equals(relationship.Type, "parts", StringComparison.OrdinalIgnoreCase)
                && string.Equals(relationship.Direction, "forward", StringComparison.OrdinalIgnoreCase))
            .ToList();

        return new(
            Id: new Mbid(source.Id),
            Title: source.Title ?? string.Empty,
            Type: NullIfBlank(source.Type),
            Relations: ToRelations(source.Relationships),
            ParentId: parent?.Work is { } whole ? new Mbid(whole.Id) : null,
            ParentTitle: NullIfBlank(parent?.Work?.Title),
            Languages: ToLanguages(source),
            Position: parent?.OrderingKey,
            PartCount: parts.Count,
            PartsTyped: parts.Count > 0 && parts.All(relationship => NullIfBlank(relationship.Work!.Type) is not null),
            Key: NullIfBlank(source.Attributes?.FirstOrDefault(attribute => string.Equals(attribute.Type, "Key", StringComparison.Ordinal))?.Value),
            Aliases: ToAliases(source.Aliases));
    }

    /// <summary>The work's languages; the single one an older document states where it lists none.</summary>
    private static List<string> ToLanguages(IWork source) =>
        source.Languages is { Count: > 0 } languages
            ? [.. languages.Where(language => !string.IsNullOrWhiteSpace(language)).Distinct(StringComparer.Ordinal)]
            : NullIfBlank(source.Language) is { } language ? [language] : [];

    /// <summary>The relation naming the work this one is a part of, and its place there, if MusicBrainz says so.</summary>
    /// <remarks>
    /// <c>parts</c> is stated once, on the whole, and served from both ends:
    /// <c>backward</c> from the movement with the symphony on the far end,
    /// <c>forward</c> from the symphony with each movement there. Only the
    /// backward one names a parent; reading the forward ones would make a
    /// symphony a part of its own first movement.
    /// </remarks>
    private static IRelationship? ParentWork(IReadOnlyList<IRelationship>? relationships)
    {
        foreach (var relationship in relationships ?? [])
        {
            if (relationship.Work is not null
                && string.Equals(relationship.Type, "parts", StringComparison.OrdinalIgnoreCase)
                && string.Equals(relationship.Direction, "backward", StringComparison.OrdinalIgnoreCase))
            {
                return relationship;
            }
        }

        return null;
    }

    /// <summary>An album's genres, most-voted first.</summary>
    public static IReadOnlyList<string> ToReleaseGroupGenres(IReleaseGroup source)
    {
        ArgumentNullException.ThrowIfNull(source);
        return ToGenres(source.Genres);
    }

    /// <summary>Curated genres, most-voted first.</summary>
    /// <remarks>
    /// MusicBrainz sends them alphabetically and a page prints the first few.
    /// The sort is stable, so a tie keeps MusicBrainz's alphabetical order and
    /// a rerun over unchanged votes stores the identical string.
    /// </remarks>
    private static List<string> ToGenres(IReadOnlyList<IGenre>? source)
    {
        var genres = new List<string>();

        foreach (var genre in (source ?? []).OrderByDescending(g => g.VoteCount))
        {
            if (NullIfBlank(genre.Name) is { } name) genres.Add(name);
        }

        return genres;
    }

    /// <summary>
    /// An artist, flattened to the fields a credit line cannot carry.
    /// </summary>
    /// <remarks>
    /// The life span is reduced to two years here rather than downstream,
    /// because this is the file that owns the decision about how much of
    /// MusicBrainz's precision the catalogue keeps — and it is the same
    /// decision <see cref="ToReleaseDate"/> makes in the other direction, for
    /// the reason given there. A release date decides which pressing outranks
    /// which; nothing sorts artists by birthday.
    /// </remarks>
    public static MusicBrainzArtist ToArtist(IArtist source)
    {
        ArgumentNullException.ThrowIfNull(source);

        return new MusicBrainzArtist(
            Id: new Mbid(source.Id),
            Name: source.Name ?? string.Empty,
            SortName: NullIfBlank(source.SortName),
            Type: NullIfBlank(source.Type),
            Disambiguation: NullIfBlank(source.Disambiguation),
            Country: NullIfBlank(source.Country),
            Gender: NullIfBlank(source.Gender),
            BeganYear: ToYear(source.LifeSpan?.Begin),
            EndedYear: ToYear(source.LifeSpan?.End),

            // Absent means "not known to have ended", which is how MusicBrainz
            // means it and what a living artist's document looks like.
            HasEnded: source.LifeSpan?.Ended ?? false,
            Genres: ToGenres(source.Genres),
            Bands: ToBands(source.Id, source.Relationships),
            Aliases: ToAliases(source.Aliases),
            Links: ToLinks(source.Relationships),
            Memberships: ToMemberships(source.Id, source.Relationships));
    }

    /// <summary>Every <c>member of band</c> relation, read from the subject's side.</summary>
    /// <remarks>
    /// <see cref="ToBands"/> drops the backward ones because it answers whose
    /// album is whose; the artist page wants both directions, so the direction is
    /// kept as <c>OtherIsGroup</c> instead of being thrown away.
    /// </remarks>
    private static List<MusicBrainzMembership> ToMemberships(Guid subject, IReadOnlyList<IRelationship>? relationships)
    {
        var memberships = new List<MusicBrainzMembership>();

        foreach (var relationship in relationships ?? [])
        {
            if (!string.Equals(relationship.Type, "member of band", StringComparison.OrdinalIgnoreCase)) continue;
            if (relationship.Artist is not { } other || other.Id == subject) continue;
            if (NullIfBlank(other.Name) is not { } name) continue;

            memberships.Add(new MusicBrainzMembership(
                new Mbid(other.Id),
                name,
                OtherIsGroup: !string.Equals(relationship.Direction, "backward", StringComparison.OrdinalIgnoreCase),
                ToYear(relationship.Begin),
                ToYear(relationship.End),
                [.. (relationship.Attributes ?? []).Select(NullIfBlank).OfType<string>()]));
        }

        return memberships;
    }

    /// <summary>Every link to a page elsewhere, in MusicBrainz's order.</summary>
    /// <remarks>Web pages only: a page puts these in an <c>href</c>, where any other scheme is a script.</remarks>
    private static List<MusicBrainzLink> ToLinks(IReadOnlyList<IRelationship>? relationships)
    {
        var links = new List<MusicBrainzLink>();

        foreach (var relationship in relationships ?? [])
        {
            if (relationship.Url?.Resource is not { IsAbsoluteUri: true } url
                || (url.Scheme != Uri.UriSchemeHttps && url.Scheme != Uri.UriSchemeHttp))
            {
                continue;
            }

            links.Add(new MusicBrainzLink(NullIfBlank(relationship.Type) ?? "other", url));
        }

        return links;
    }

    /// <summary>The artist's other names, flattened to what picks a Latin one.</summary>
    /// <remarks>
    /// Blank names are dropped rather than carried: WS/2 answers absent text
    /// with <c>""</c> rather than null, and an empty alias is Latin by every
    /// test — it contains no letter that is not — so an unfiltered list hands
    /// the picker a winner that prints as nothing at all.
    /// </remarks>
    private static List<MusicBrainzAlias> ToAliases(IReadOnlyList<IAlias>? aliases)
    {
        var mapped = new List<MusicBrainzAlias>();

        foreach (var alias in aliases ?? [])
        {
            if (NullIfBlank(alias.Name) is not { } name) continue;

            mapped.Add(new MusicBrainzAlias(
                name,
                NullIfBlank(alias.Locale),
                alias.Primary,
                NullIfBlank(alias.Type)));
        }

        return mapped;
    }

    /// <summary>The groups an artist belongs to, from either end of the relation.</summary>
    /// <remarks>
    /// <b>The direction is the whole of this function.</b> MusicBrainz states
    /// <c>member of band</c> once and serves it from both artists: fetched on the
    /// person it comes back <c>forward</c> with the <i>group</i> in
    /// <c>relationship.Artist</c>, and fetched on the group it comes back
    /// <c>backward</c> with the <i>member</i> there instead. Read without
    /// checking, a group's document reports every one of its members as a band
    /// that group belongs to — so Dire Straits would be recorded as a member of
    /// Mark Knopfler, and the rule that reads this would put a band's own albums
    /// on its members' shelves and nothing on its own.
    ///
    /// <b>A backward relation is dropped, not resolved to the subject.</b> It is
    /// the same fact seen from the other side, so keeping it would be recording
    /// that the group belongs to its own member — and the group is the subject,
    /// which contributes nothing about the subject's own memberships. Measured
    /// against the real documents: Dire Straits' lookup returns nine
    /// <c>member of band</c> relations and every one is <c>backward</c>, so this
    /// method returns an empty list for a band and the full list for a person.
    /// The subject's id is passed in for the self-check below, not to resolve
    /// the far end.
    ///
    /// Ended memberships are kept. Mark Knopfler left Dire Straits in 1995 and
    /// <i>Brothers in Arms</i> is no less his for it; a rule that read
    /// <c>ended</c> would empty the shelf of every band that has broken up.
    /// </remarks>
    private static List<Mbid> ToBands(Guid subject, IReadOnlyList<IRelationship>? relationships)
    {
        if (relationships is null || relationships.Count == 0) return [];

        var bands = new List<Mbid>();

        foreach (var relationship in relationships)
        {
            if (!string.Equals(relationship.Type, "member of band", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (relationship.Artist is not { } other) continue;

            // Forward: the subject is the member and the other end is the band.
            // Backward: the other end is the member, so the band is the subject —
            // which contributes nothing about the subject's own memberships.
            var band = string.Equals(relationship.Direction, "backward", StringComparison.OrdinalIgnoreCase)
                ? (Guid?)null
                : other.Id;

            if (band is null || band.Value == subject) continue;

            var id = new Mbid(band.Value);
            if (!bands.Contains(id)) bands.Add(id);
        }

        return bands;
    }

    public static MusicBrainzRelease ToRelease(IRelease source)
    {
        var tracks = new List<MusicBrainzTrack>();
        var media = new List<MusicBrainzMediumSummary>(source.Media?.Count ?? 0);

        foreach (var medium in source.Media ?? [])
        {
            media.Add(new MusicBrainzMediumSummary(
                Position: medium.Position,
                Format: NullIfBlank(medium.Format),
                TrackCount: medium.TrackCount,
                Title: NullIfBlank(medium.Title)));

            foreach (var track in medium.Tracks ?? [])
            {
                tracks.Add(new MusicBrainzTrack(
                    DiscNumber: medium.Position,
                    // Position is nullable on the wire and never absent in
                    // practice; 0 marks the one case where it was, rather than
                    // silently renumbering the disc.
                    Position: track.Position ?? 0,
                    Number: NullIfBlank(track.Number),
                    Title: track.Title ?? string.Empty,
                    Length: track.Length,
                    RecordingId: track.Recording is { } recording ? new Mbid(recording.Id) : null,
                    Credits: ToCredits(track.ArtistCredit),
                    Id: new Mbid(track.Id)));
            }
        }

        tracks.Sort(static (left, right) => left.DiscNumber != right.DiscNumber
            ? left.DiscNumber.CompareTo(right.DiscNumber)
            : left.Position.CompareTo(right.Position));

        var group = source.ReleaseGroup;

        return new MusicBrainzRelease(
            Id: new Mbid(source.Id),
            Title: source.Title ?? string.Empty,
            ReleasedOn: ToReleaseDate(source.Date),
            Country: NullIfBlank(source.Country),
            Status: NullIfBlank(source.Status),
            Barcode: NullIfBlank(source.Barcode),
            Labels: ToLabels(source.LabelInfo),
            ReleaseGroupId: group is null ? null : new Mbid(group.Id),
            ReleaseGroupTitle: NullIfBlank(group?.Title),
            PrimaryType: NullIfBlank(group?.PrimaryType),
            SecondaryTypes: group?.SecondaryTypes ?? [],
            Credits: ToCredits(source.ArtistCredit),
            Tracks: tracks,
            Media: media,
            Asin: NullIfBlank(source.Asin),
            Script: NullIfBlank(source.TextRepresentation?.Script),
            ReleaseGroupFirstYear: ToYear(group?.FirstReleaseDate));
    }

    /// <summary>A browse result: a release, counted but not listed.</summary>
    /// <remarks>
    /// The media are mapped for their <c>TrackCount</c> alone — a browse carries
    /// no tracks, and asking for them is what makes the browse start dropping
    /// releases (see <c>MusicBrainzCatalogue.BrowseIncludes</c>).
    /// </remarks>
    public static MusicBrainzReleaseCandidate ToReleaseCandidate(IRelease source)
    {
        var media = new List<MusicBrainzMediumSummary>(source.Media?.Count ?? 0);

        foreach (var medium in source.Media ?? [])
        {
            media.Add(new MusicBrainzMediumSummary(
                Position: medium.Position,
                Format: NullIfBlank(medium.Format),
                TrackCount: medium.TrackCount));
        }

        var group = source.ReleaseGroup;

        return new MusicBrainzReleaseCandidate(
            Id: new Mbid(source.Id),
            Title: source.Title ?? string.Empty,
            ReleasedOn: ToReleaseDate(source.Date),
            Country: NullIfBlank(source.Country),
            Status: NullIfBlank(source.Status),
            Barcode: NullIfBlank(source.Barcode),
            ReleaseGroupId: group is null ? null : new Mbid(group.Id),
            ReleaseGroupTitle: NullIfBlank(group?.Title),
            PrimaryType: NullIfBlank(group?.PrimaryType),
            SecondaryTypes: group?.SecondaryTypes ?? [],
            Media: media);
    }

    /// <summary>A browse result: an album, with none of its pressings.</summary>
    /// <remarks>
    /// The types are kept exactly as MusicBrainz spells them — <c>Album</c>,
    /// <c>Compilation</c>, <c>DJ-mix</c> — because the rule that reads them
    /// (<c>Discography.IsGap</c>) is written against those spellings and a
    /// tidied-up copy here would break it silently.
    ///
    /// Only the year of the first release survives, which is the opposite of
    /// <see cref="ToReleaseCandidate"/>'s decision and deliberate: editions are
    /// sorted by date and a reissue outranking an original is a real failure,
    /// while a discography is a list of records with a year beside each.
    /// </remarks>
    public static MusicBrainzReleaseGroup ToReleaseGroup(IReleaseGroup source)
    {
        ArgumentNullException.ThrowIfNull(source);

        return new MusicBrainzReleaseGroup(
            Id: new Mbid(source.Id),
            Title: source.Title ?? string.Empty,
            PrimaryType: NullIfBlank(source.PrimaryType),
            SecondaryTypes: source.SecondaryTypes ?? [],
            FirstReleaseYear: ToYear(source.FirstReleaseDate));
    }

    /// <summary>An album search hit: the browse shape, plus the billing line, the edition count and the score.</summary>
    public static MusicBrainzReleaseGroupMatch ToReleaseGroupMatch(ISearchResult<IReleaseGroup> source) =>
        new(
            Group: ToReleaseGroup(source.Item),
            Credits: ToCredits(source.Item.ArtistCredit),
            Editions: source.Item.Releases?.Count ?? 0,
            Score: source.Score);

    /// <summary>A search hit: the browse shape, plus the billing line and the score.</summary>
    public static MusicBrainzReleaseMatch ToReleaseMatch(ISearchResult<IRelease> source) =>
        new(
            Release: ToReleaseCandidate(source.Item),
            Credits: ToCredits(source.Item.ArtistCredit),
            Score: source.Score);

    /// <summary>Every release the recording appears on, and where on it.</summary>
    /// <remarks>
    /// A recording lookup that includes media gets back only the medium and the
    /// track that hold this recording, not the release's whole contents — which
    /// is why <see cref="IMusicBrainzCatalogue.GetReleaseAsync"/> exists as a
    /// separate call for when the whole track list is the question.
    ///
    /// The first medium is taken rather than searched for, because the tracks
    /// in this response carry no recording reference to search <i>by</i>. The
    /// case it gets wrong is a recording appearing twice on one release — a
    /// hidden reprise, a bonus-disc repeat — where the second appearance is
    /// dropped. Rare, visible in the track number when it happens, and not
    /// worth a second round trip per release to fix.
    /// </remarks>
    private static List<MusicBrainzAppearance> ToAppearances(IRecording source)
    {
        var releases = source.Releases;
        if (releases is null || releases.Count == 0) return [];

        var appearances = new List<MusicBrainzAppearance>(releases.Count);

        foreach (var release in releases)
        {
            var medium = release.Media?.Count > 0 ? release.Media[0] : null;
            var track = medium?.Tracks?.Count > 0 ? medium.Tracks[0] : null;
            var group = release.ReleaseGroup;

            appearances.Add(new MusicBrainzAppearance(
                ReleaseId: new Mbid(release.Id),
                ReleaseTitle: release.Title ?? string.Empty,
                ReleasedOn: ToReleaseDate(release.Date),
                Country: NullIfBlank(release.Country),
                Status: NullIfBlank(release.Status),
                ReleaseGroupId: group is null ? null : new Mbid(group.Id),
                ReleaseGroupTitle: NullIfBlank(group?.Title),
                PrimaryType: NullIfBlank(group?.PrimaryType),
                DiscNumber: medium?.Position,
                TrackPosition: track?.Position,
                TrackNumber: NullIfBlank(track?.Number),
                TrackCount: medium?.TrackCount));
        }

        return appearances;
    }

    /// <summary>
    /// The work this recording is a performance of, if MusicBrainz links one:
    /// the first whose title names no other movement than the recording's
    /// (<see cref="MovementNumbers"/>), else the first.
    /// </summary>
    private static IWork? PerformedWork(string? title, IReadOnlyList<IRelationship>? relationships)
    {
        var works = (relationships ?? []).Select(relationship => relationship.Work).OfType<IWork>().ToList();

        return works.FirstOrDefault(work => title is null || work.Title is null || !MovementNumbers.Disagree(title, work.Title))
            ?? works.FirstOrDefault();
    }

    /// <summary>
    /// Every relationship that points at an artist, flattened to that artist.
    /// </summary>
    /// <remarks>
    /// Relationships to works, releases, places and URLs are dropped here rather
    /// than filtered later: this file exists so that MusicBrainz's shape stops at
    /// its boundary, and a relation with no artist has nothing the catalogue can
    /// store. The work link is read separately by <see cref="PerformedWork"/>,
    /// and the places, areas and the performance's dates by <see cref="ToSessions"/>.
    ///
    /// <see cref="MusicBrainzRelation.Attribute"/> is the first attribute, which
    /// is what <c>Relationship.Attribute</c>'s single column stores;
    /// <see cref="MusicBrainzRelation.Attributes"/> is all of them — "guitar"
    /// and "guest" on one performer link — which is what a contribution prints.
    /// </remarks>
    private static List<MusicBrainzRelation> ToRelations(IReadOnlyList<IRelationship>? relationships)
    {
        if (relationships is null || relationships.Count == 0) return [];

        var mapped = new List<MusicBrainzRelation>(relationships.Count);

        foreach (var relationship in relationships)
        {
            if (relationship.Artist is not { } artist) continue;

            mapped.Add(new MusicBrainzRelation(
                Type: relationship.Type ?? string.Empty,
                Attribute: relationship.Attributes is { Count: > 0 } attributes
                    ? NullIfBlank(attributes[0])
                    : null,
                ArtistId: new Mbid(artist.Id),
                // The target credit is how this relationship printed the name —
                // an orchestra billed under a former name on a 1962 pressing.
                // Absent far more often than an artist credit's, so the artist's
                // own name is the ordinary answer rather than the fallback.
                Name: NullIfBlank(relationship.TargetCredit) ?? artist.Name ?? string.Empty,
                SortName: NullIfBlank(artist.SortName),
                ArtistType: NullIfBlank(artist.Type),
                Disambiguation: NullIfBlank(artist.Disambiguation),
                Attributes: [.. (relationship.Attributes ?? []).Select(NullIfBlank).OfType<string>()],
                Begin: ToReleaseDate(relationship.Begin),
                End: ToReleaseDate(relationship.End)));
        }

        return mapped;
    }

    /// <summary>Every place and area link, and the <c>performance</c> link to the work: where and when it was played.</summary>
    private static List<MusicBrainzSession> ToSessions(IReadOnlyList<IRelationship>? relationships)
    {
        var mapped = new List<MusicBrainzSession>();

        foreach (var relationship in relationships ?? [])
        {
            var (id, name) = relationship switch
            {
                { Place: { } place } => (place.Id, place.Name),
                { Area: { } area } => (area.Id, area.Name),
                { Work: { } work } when string.Equals(relationship.Type, "performance", StringComparison.OrdinalIgnoreCase) => (work.Id, work.Title),
                _ => (Guid.Empty, null),
            };

            if (id == Guid.Empty) continue;

            mapped.Add(new MusicBrainzSession(
                Type: relationship.Type ?? string.Empty,
                TargetId: new Mbid(id),
                Name: NullIfBlank(relationship.TargetCredit) ?? name ?? string.Empty,
                Begin: ToReleaseDate(relationship.Begin),
                End: ToReleaseDate(relationship.End)));
        }

        return mapped;
    }

    private static List<MusicBrainzCredit> ToCredits(IReadOnlyList<INameCredit>? credits)
    {
        if (credits is null || credits.Count == 0) return [];

        var mapped = new List<MusicBrainzCredit>(credits.Count);

        foreach (var credit in credits)
        {
            var artist = credit.Artist;

            mapped.Add(new MusicBrainzCredit(
                ArtistId: artist is null ? null : new Mbid(artist.Id),
                // The credit's own name is what is printed on this release; the
                // artist's is their canonical one. Preferring the former is what
                // keeps "Bowie" from becoming "David Bowie" on a sleeve that
                // never said so.
                Name: NullIfBlank(credit.Name) ?? artist?.Name ?? string.Empty,
                SortName: NullIfBlank(artist?.SortName),
                JoinPhrase: NullIfBlank(credit.JoinPhrase),
                Disambiguation: NullIfBlank(artist?.Disambiguation),
                ArtistType: NullIfBlank(artist?.Type)));
        }

        return mapped;
    }

    private static List<MusicBrainzLabel> ToLabels(IReadOnlyList<ILabelInfo>? labels)
    {
        if (labels is null || labels.Count == 0) return [];

        var mapped = new List<MusicBrainzLabel>(labels.Count);

        foreach (var info in labels)
        {
            mapped.Add(new MusicBrainzLabel(
                Id: info.Label is { } label ? new Mbid(label.Id) : null,
                Name: NullIfBlank(info.Label?.Name),
                CatalogNumber: NullIfBlank(info.CatalogNumber)));
        }

        return mapped;
    }

    /// <summary>
    /// A MusicBrainz partial date, kept partial.
    /// </summary>
    /// <remarks>
    /// <c>MetaBrainz.MusicBrainz.PartialDate</c> offers <c>NearestDate</c>,
    /// which fills the unknown parts in with January the 1st. Using it would
    /// turn "released in 1969" into "released on 1 January 1969" — a claim
    /// nobody made, indistinguishable afterwards from one that was, and exactly
    /// the value that makes a reissue outrank an original when editions are
    /// sorted by date.
    /// </remarks>
    private static ReleaseDate? ToReleaseDate(PartialDate? date) =>
        date is { IsEmpty: false, Year: { } year } ? new ReleaseDate(year, date.Month, date.Day) : null;

    /// <summary>The year of a partial date, which is the part that is always there.</summary>
    private static int? ToYear(PartialDate? date) =>
        date is { IsEmpty: false, Year: { } year } ? year : null;

    /// <summary>
    /// MusicBrainz sends <c>""</c> for absent text, not null. Both mean the same
    /// thing and only one of them survives a <c>?.</c> chain, so they are made
    /// the same thing here.
    /// </summary>
    private static string? NullIfBlank(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value;
}
