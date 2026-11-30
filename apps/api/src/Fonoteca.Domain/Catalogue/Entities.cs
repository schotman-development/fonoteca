using Fonoteca.Domain.Abstractions;

namespace Fonoteca.Domain.Catalogue;

/*
 * THE ENTITY GRAPH.
 *
 * Shaped like MusicBrainz, not like a filesystem. This is the one decision in
 * the whole scaffold that would otherwise force a rewrite later, so it is made
 * up front even though nothing populates it yet.
 *
 * A flat artist -> album -> track schema cannot answer "every recording of this
 * composition", "everything this engineer worked on", or "this performance
 * across seven releases" — and those questions are the entire difference
 * between a file browser and a library manager.
 *
 * Only half of this is forward-looking. The Recording <-> MediaFile split is
 * already mandatory for the dedupe requirement, because "the same recording in
 * five encodings" IS the core problem statement. Modelling the rest of the
 * graph while we are here is the cheap part.
 */

/// <summary>A composition: the abstract piece, independent of any performance.</summary>
/// <remarks>
/// Sparse by design. Most pop releases never populate this; classical and jazz
/// libraries live or die by it. Absence is normal, not an error.
/// </remarks>
public sealed class Work
{
    public required WorkId Id { get; init; }
    public required string Title { get; set; }

    /// <summary>What Subsonic names it when <see cref="Title"/> is not in Latin script.</summary>
    /// <remarks>
    /// <see cref="Artist.LatinName"/>'s twin, by the same rule
    /// (<see cref="LatinNames.Of"/>) off the work's own aliases: a Russian
    /// pressing's <c>Щелкунчик, op. 71</c> beside its composer printed as
    /// Pyotr Ilyich Tchaikovsky. Null where the title is Latin already, and
    /// beside the title rather than over it, so the tag write keeps what
    /// MusicBrainz says. Set wherever a work's whole document arrives
    /// (<c>CatalogueWriter.Describe</c>); a parent minted from a stub has none
    /// until it is described.
    /// </remarks>
    public string? LatinTitle { get; set; }

    public Mbid? Mbid { get; set; }

    /// <summary>e.g. "Symphony", "Song". Free text mirroring MusicBrainz work types.</summary>
    public string? Type { get; set; }

    /// <summary>The work this is a part of — the symphony a movement belongs to — or null.</summary>
    /// <remarks>
    /// One level up, as MusicBrainz's <c>parts</c> relation states it. The
    /// parent row is minted from the stub that relation carries, so it has a
    /// title and an MBID and no writers; the parent stage then asks what it is
    /// a part of in turn (<see cref="PartOfLookupUtc"/>), and the chain climbs
    /// to the whole piece, which <see cref="WorkTree.Top"/> reads.
    /// </remarks>
    public WorkId? ParentId { get; set; }
    public Work? Parent { get; set; }

    /// <summary>When MusicBrainz was last asked what this work is a part of.</summary>
    /// <remarks>
    /// The parent stage's "we asked" stamp (rule 1), set on works other works
    /// are parts of: a stub minted from a <c>parts</c> relation names the parent
    /// and not the parent's own parent, so the climb costs one lookup a level.
    /// Set when the answer is "part of nothing" too, and that answer is asked
    /// again after a week; a work found to have a parent is never asked again.
    /// </remarks>
    public DateTimeOffset? PartOfLookupUtc { get; set; }

    /// <summary>The languages its words are in, ISO 639-3, as <see cref="FileGenres.Split"/> reads them.</summary>
    public string? Languages { get; set; }

    /// <summary>Its place in its parent's order of parts: the movement's number.</summary>
    public int? Position { get; set; }

    /// <summary>How many parts MusicBrainz lists for it, where it has any.</summary>
    public int? PartCount { get; set; }

    /// <summary>Whether MusicBrainz lists parts for it and gives every one of them a type.</summary>
    /// <remarks>
    /// What makes an untyped top a collection rather than a piece
    /// (<see cref="WorkTree.Cut"/>): read off the work's own lookup, which
    /// names each part's type, so it speaks for the parts not held here too.
    /// False until the work is described.
    /// </remarks>
    public bool PartsTyped { get; set; }

    /// <summary>Its key as MusicBrainz states it: "B-flat minor".</summary>
    public string? Key { get; set; }

    /// <summary>When MusicBrainz was last asked for this work's type, key, languages and parts.</summary>
    /// <remarks>
    /// The works stage's "we asked" stamp (rule 1), set when MusicBrainz no
    /// longer knows the work too. Never asked again: a work's language and its
    /// parts are not facts MusicBrainz gains over time the way it gains genres.
    /// </remarks>
    public DateTimeOffset? DescribedUtc { get; set; }

    /// <summary>When its composer began writing it, as <see cref="ReleaseDate"/> writes a date.</summary>
    /// <remarks>
    /// Off this work's own composer links, wherever its lookup arrives — on a
    /// whole piece the years it was written, which its movements' links do not
    /// carry. A column rather than the links themselves, so a parent work
    /// gains no <see cref="Contribution"/> rows for the tag write, the smart
    /// playlists and the composer to start reading through the piece.
    /// </remarks>
    public string? ComposedBegin { get; set; }

    /// <summary>When it was finished; <see cref="ComposedBegin"/>'s twin.</summary>
    public string? ComposedEnd { get; set; }

    /// <summary>Apple Music Classical's id for the piece, where the work is that catalogue's and not MusicBrainz's.</summary>
    /// <remarks>
    /// The provenance and the key (ADR 0019): a recording MusicBrainz links to
    /// no work is linked to the piece Apple's album page names for its track,
    /// minted here with no <see cref="Mbid"/> and found again by this id. Such
    /// a row is MusicBrainz's to replace — the day it links the recording, the
    /// recording moves to that work and this one goes once nothing performs
    /// it — and it has no parent, no type and no description, since Apple's
    /// pages name the piece and nothing about it.
    /// </remarks>
    public string? AppleWorkId { get; set; }

    public ICollection<Recording> Recordings { get; init; } = [];
    public ICollection<Relationship> Relationships { get; init; } = [];

    /// <summary>Who wrote it, as MusicBrainz states it: composer, lyricist, arranger.</summary>
    public ICollection<Contribution> Contributions { get; init; } = [];
}

/// <summary>
/// A specific captured performance. The dedupe anchor, and what AcoustID identifies.
/// </summary>
/// <remarks>
/// The pivot of the whole model. One recording may exist as many files (a FLAC
/// rip, a 320kbps MP3, a hi-res download) and appear on many releases (album,
/// compilation, remaster). Neither of those is a duplicate in any meaningful
/// sense — they are versions and appearances, which is precisely what a naive
/// schema cannot express.
/// </remarks>
public sealed class Recording
{
    public required RecordingId Id { get; init; }
    public required string Title { get; set; }
    public Mbid? Mbid { get; set; }

    /// <summary>Canonical length. Individual files may differ slightly across encodings.</summary>
    public TimeSpan? Duration { get; set; }

    public WorkId? WorkId { get; set; }
    public Work? Work { get; set; }

    /// <summary>Who linked <see cref="WorkId"/>: a person or an agent, or null where MusicBrainz or Apple did.</summary>
    /// <remarks>
    /// Describing the recording again keeps a person's or an agent's link
    /// (<see cref="WorkSources"/>), whatever MusicBrainz links.
    /// </remarks>
    public string? WorkSource { get; set; }

    /// <summary>
    /// The recording's ISRC as the shop that delivered it stated it, or null.
    /// </summary>
    /// <remarks>
    /// Stored for one use: a recording minted from a download has no MBID, and
    /// the ISRC is what a later look at MusicBrainz finds it by when the barcode
    /// finds no release (ADR 0011). MusicBrainz's own are in <see cref="Isrcs"/>.
    /// </remarks>
    public string? Isrc { get; set; }

    /// <summary>Every ISRC MusicBrainz lists for this recording, comma-separated, or null.</summary>
    /// <remarks>
    /// Apart from <see cref="Isrc"/> because the two answer different
    /// questions: that one is what a shop said and is how a minted recording is
    /// found again, this one is what MusicBrainz says and is rewritten whenever
    /// the recording is described.
    /// </remarks>
    public string? Isrcs { get; set; }

    /// <summary>MusicBrainz's genres for this performance, most-voted first, or null.</summary>
    public string? Genres { get; set; }

    /// <summary>
    /// When MusicBrainz was last asked to describe this recording, answer or not.
    /// </summary>
    /// <remarks>
    /// Rule 1's stamp for the recording stage. A recording that came back with
    /// no genre is asked again after a week, as every source that gains answers
    /// over time is; one that found genres is not, because its credits and ISRCs
    /// arrived in the same answer.
    /// </remarks>
    public DateTimeOffset? DescribedUtc { get; set; }

    /// <summary>
    /// Every artist MusicBrainz links to this performance — producer, engineer,
    /// each player and their instrument — as it states them.
    /// </summary>
    public ICollection<Contribution> Contributions { get; init; } = [];

    /// <summary>Where and when it was performed, as MusicBrainz states it — see <see cref="RecordingSession"/>.</summary>
    public ICollection<RecordingSession> Sessions { get; init; } = [];

    /// <summary>Its words, or the stamp saying nobody had any — see <see cref="RecordingLyrics"/>.</summary>
    public RecordingLyrics? Lyrics { get; set; }

    /// <summary>Every file that holds this recording — the version set for dedupe.</summary>
    public ICollection<MediaFile> Files { get; init; } = [];

    /// <summary>Every release this recording appears on.</summary>
    public ICollection<Track> Tracks { get; init; } = [];

    public ICollection<ArtistCredit> Credits { get; init; } = [];
    public ICollection<Relationship> Relationships { get; init; } = [];
}

/// <summary>An album as an idea, across all its editions.</summary>
public sealed class ReleaseGroup
{
    public required ReleaseGroupId Id { get; init; }
    public required string Title { get; set; }
    public Mbid? Mbid { get; set; }

    /// <summary>Album, EP, Single, Compilation, Live, Soundtrack.</summary>
    public string? PrimaryType { get; set; }

    /// <summary>
    /// Live, Compilation, Remix, Soundtrack — comma-separated, because a group
    /// can carry several and none of them is worth its own table yet.
    /// </summary>
    /// <remarks>
    /// What tells a rip of an album from a rip of an anthology after the fact.
    /// Attribution does not gate on it — a compilation is a real release and
    /// somebody owns it — but a reviewer asking why forty tracks landed
    /// somewhere unexpected wants to see "Compilation" without another lookup.
    /// </remarks>
    public string? SecondaryTypes { get; set; }

    public int? FirstReleaseYear { get; set; }

    /// <summary>
    /// Somebody wants this record, whether or not the library holds it.
    /// </summary>
    /// <remarks>
    /// <b><see cref="Artist.Followed"/>'s counterpart one level down, and the
    /// second fact in this catalogue that is not derived from anything.</b> A
    /// person sets it, nothing can recompute it, and a rescan must never touch
    /// it.
    ///
    /// <b>It is a filter, not an instruction.</b> Nothing searches for a
    /// monitored record, nothing buys one, and no pass reads this column —
    /// acquisition here is still a person who searched, read a track list and
    /// pressed a button, which is the standing rule in <c>CLAUDE.md</c> and on
    /// the acquire screen itself. What it changes is which records that screen
    /// is willing to show: the shelf of gaps grows with every artist followed,
    /// and past a few dozen a list of everything they never released is not a
    /// list anybody reads.
    ///
    /// <b>Default false, and that decides the whole feature.</b> The discography
    /// browse writes a followed artist's entire back catalogue at once, so
    /// defaulting this true would make the shelf exactly as long as it is
    /// without the column — the work merely inverted from choosing what to want
    /// into dismissing what you do not. So the first browse is a baseline that
    /// monitors nothing, and <c>EnrichmentService.FetchDiscographyAsync</c>
    /// monitors what turns up on a <i>later</i> browse: records that appeared
    /// after somebody said they cared. Marking anything older is a deliberate
    /// press on the artist page.
    /// </remarks>
    public bool Monitored { get; set; }

    /// <summary>
    /// The lead section of the album's English Wikipedia article, as plain text.
    /// </summary>
    /// <remarks>
    /// On the group rather than the release because the article is about the
    /// album, not a pressing. Found through Wikidata's <c>P436</c>, the
    /// MusicBrainz release group id, and credited by <see cref="ReviewUrl"/>.
    /// </remarks>
    public string? ReviewText { get; set; }

    /// <summary>The article <see cref="ReviewText"/> was taken from.</summary>
    public string? ReviewUrl { get; set; }

    /// <summary>
    /// What a person corrected about the album, by field, as JSON — see <c>PersonEdits</c>.
    /// </summary>
    /// <remarks>
    /// The album's own fields — title, billing line, type, first release year,
    /// review — on the album rather than on whichever edition a page happens to
    /// display, which changes as pressings are proved and sleeves stored. A
    /// pressing's own facts stay on <see cref="Release.EditsJson"/>. The tag
    /// write reads the title, the billing line and the year from here.
    /// </remarks>
    public string? EditsJson { get; set; }

    /// <summary>When an article was last looked for, answer or not.</summary>
    public DateTimeOffset? ReviewLookupUtc { get; set; }

    /// <summary>MusicBrainz's genres for the album, most-voted first, comma-separated, or null.</summary>
    /// <remarks>
    /// On the group because MusicBrainz's votes are: a release's own genres are
    /// a far sparser vote, and the album page and the tag write want one answer
    /// for every edition.
    /// </remarks>
    public string? Genres { get; set; }

    /// <summary>When the genres were last asked for, answer or not. None found is asked again after a week.</summary>
    public DateTimeOffset? GenresLookupUtc { get; set; }

    /// <summary>Who stated <see cref="Genres"/>: a shop, a person or an agent, or null where they are MusicBrainz's.</summary>
    /// <remarks>
    /// A shop is asked only where MusicBrainz has no genre for the album or any
    /// of its recordings (ADR 0020), and its genres are stated as MusicBrainz
    /// states them (<see cref="ShopGenres"/>); MusicBrainz is still asked
    /// weekly, and its answer replaces the shop's. A person's or an agent's
    /// (<see cref="GenreSources"/>) no rule replaces.
    /// </remarks>
    public string? GenresSource { get; set; }

    /// <summary>When the shops were last asked for the album's genres, answer or not. None found is asked again after a week.</summary>
    public DateTimeOffset? ShopGenresLookupUtc { get; set; }

    /// <summary>When Apple Music Classical was last asked about the album, answer or not.</summary>
    /// <remarks>
    /// The classical stage's "we asked" stamp (rule 1, ADR 0019). An album Apple
    /// carries no record of is asked again a week later, since Apple's catalogue
    /// grows; one it carries (<see cref="AppleClassicalAlbumId"/>) never is.
    /// </remarks>
    public DateTimeOffset? ClassicalLookupUtc { get; set; }

    /// <summary>Apple's id for the record the last answer came from, or null where none was found — the provenance.</summary>
    public string? AppleClassicalAlbumId { get; set; }

    /// <summary>
    /// The album folder whose files' own tags this album was made from, or null
    /// for every album a provider or a person named.
    /// </summary>
    /// <remarks>
    /// The provenance and the key: one album per folder (<see cref="TagAlbums"/>),
    /// found again by it and rebuilt from the tags on every attribution run, so
    /// it follows the files. Any other filing of a file takes it out.
    /// </remarks>
    public string? TagFolder { get; set; }

    public ICollection<Release> Releases { get; init; } = [];
    public ICollection<ArtistCredit> Credits { get; init; } = [];

    /// <summary>Every file held to this album, whether or not an edition of it is claimed.</summary>
    public ICollection<MediaFile> Files { get; init; } = [];
}

/// <summary>A specific published edition: this pressing, this remaster, this region.</summary>
public sealed class Release
{
    public required ReleaseId Id { get; init; }
    public required string Title { get; set; }
    public Mbid? Mbid { get; set; }

    public ReleaseGroupId? ReleaseGroupId { get; set; }
    public ReleaseGroup? ReleaseGroup { get; set; }

    public string? Country { get; set; }

    /// <summary>
    /// When this edition came out, to whatever precision MusicBrainz knows.
    /// </summary>
    /// <remarks>
    /// A <see cref="ReleaseDate"/> rather than a <see cref="DateOnly"/>, and the
    /// distinction is not pedantry: MusicBrainz dates a great many releases to a
    /// year alone, and a <c>DateOnly</c> column can hold none of them. Half the
    /// author's library is in that position — <i>Sloe Gin</i> 2007, <i>Royal
    /// Tea</i> 2020 — so the old column silently discarded the date for every one
    /// of them, and the alternative, widening 2007 to the 1st of January, invents
    /// a claim nobody made and then sorts a reissue ahead of the original on the
    /// strength of it.
    ///
    /// Stored as three plain columns and read back through here, which also
    /// makes the year something the database can sort and filter on — the one
    /// part of a release date anybody browsing albums actually asks for.
    /// </remarks>
    public ReleaseDate? Released
    {
        get => ReleasedYear is { } year ? new ReleaseDate(year, ReleasedMonth, ReleasedDay) : null;
        set
        {
            ReleasedYear = value?.Year;
            ReleasedMonth = value?.Month;
            ReleasedDay = value?.Day;
        }
    }

    /// <summary>The year, present whenever anything about the date is.</summary>
    public int? ReleasedYear { get; set; }

    /// <summary>The month, when MusicBrainz knows it. Null means unknown, never January.</summary>
    public int? ReleasedMonth { get; set; }

    public int? ReleasedDay { get; set; }

    /// <summary>Official, Promotion, Bootleg, Pseudo-Release.</summary>
    /// <remarks>
    /// The stated tie-break when two editions fit a set of files identically,
    /// and the first thing to look at when an attribution seems wrong.
    /// </remarks>
    public string? Status { get; set; }

    /// <summary>MusicBrainz's own note, where two editions share a title.</summary>
    public string? Disambiguation { get; set; }

    public string? Label { get; set; }
    public string? CatalogNumber { get; set; }
    public string? Barcode { get; set; }

    /// <summary>
    /// When MusicBrainz was last asked about a release a download minted with no
    /// MBID (ADR 0011), by its barcode and its recordings' ISRCs.
    /// </summary>
    /// <remarks>
    /// Rule 1: keyed on "we asked", stamped when the answer was nothing, and
    /// asked again after a week (<c>MusicBrainzCatchUp.AskAgainAfter</c>), since
    /// MusicBrainz gains releases. A release found there stops being one of
    /// these: its files move to MusicBrainz's and it is removed.
    /// </remarks>
    public DateTimeOffset? ProviderCheckedUtc { get; set; }

    /// <summary>Expected track count, for detecting an incomplete rip.</summary>
    public int? TrackCount { get; set; }

    /// <summary>How many discs, so a one-of-two rip is visible as one.</summary>
    public int? DiscCount { get; set; }

    /// <summary>
    /// CD, Digital Media, 12" Vinyl — joined with "+" for a mixed release.
    /// </summary>
    /// <remarks>
    /// Carried because it is the honest explanation for a partial rip: a
    /// <c>CD+DVD-Video</c> release is missing half its track list on any library
    /// that holds only the audio, and without the format that reads as damage.
    /// </remarks>
    public string? MediumFormats { get; set; }

    /// <summary>Amazon's identifier for the product, as MusicBrainz states it.</summary>
    public string? Asin { get; set; }

    /// <summary>The script its titles are written in, ISO 15924: <c>Latn</c>, <c>Jpan</c>.</summary>
    public string? Script { get; set; }

    /// <summary>When MusicBrainz was last asked for this release's ASIN, script and track ids.</summary>
    /// <remarks>
    /// The releases stage's "we asked" stamp (rule 1), for releases filed before
    /// those were kept; the attribution pass sets it on every release it writes
    /// from a lookup. Set when MusicBrainz no longer knows the release too.
    /// </remarks>
    public DateTimeOffset? DescribedUtc { get; set; }

    /// <summary>
    /// What a person changed on the album page, by field, as JSON.
    /// </summary>
    /// <remarks>
    /// <see cref="Artist.EditsJson"/>'s counterpart, for the same reason, and
    /// only for this pressing's own facts — its date, label, barcode. The
    /// album's are on <see cref="ReleaseGroup.EditsJson"/>.
    /// </remarks>
    public string? EditsJson { get; set; }

    public ICollection<Track> Tracks { get; init; } = [];
    public ICollection<ArtistCredit> Credits { get; init; } = [];
    public ICollection<MediaFile> Files { get; init; } = [];
}

/// <summary>A recording's position on a release. The join, with its own identity.</summary>
public sealed class Track
{
    public required TrackId Id { get; init; }

    public required ReleaseId ReleaseId { get; init; }
    public Release? Release { get; set; }

    public required RecordingId RecordingId { get; init; }
    public Recording? Recording { get; set; }

    public required int Position { get; set; }
    public int DiscNumber { get; set; } = 1;

    /// <summary>
    /// The number as printed, which is not always the position: "A1", "12a".
    /// </summary>
    public string? Number { get; set; }

    /// <summary>Track title as printed on this release, which can differ from the recording's.</summary>
    public string? Title { get; set; }

    /// <summary>MusicBrainz's id for this position on this release, which the recording's is not.</summary>
    public Mbid? Mbid { get; set; }

    /// <summary>The title of the disc this track is on, where the release prints one.</summary>
    public string? MediumTitle { get; set; }

    /// <summary>The format of the disc this track is on: CD, 12" Vinyl, Hybrid SACD (SACD layer).</summary>
    /// <remarks>
    /// Per track rather than read off <see cref="Release.MediumFormats"/>, because
    /// a CD+DVD-Video set or a hybrid SACD's two layers are two answers.
    /// </remarks>
    public string? MediumFormat { get; set; }

    /// <summary>
    /// How long this track runs <i>on this release</i>.
    /// </summary>
    /// <remarks>
    /// Not the same number as <see cref="Recording.Duration"/>, and the
    /// difference is the whole reason attribution can tell one edition from
    /// another. A recording has one canonical length; each release prints its
    /// own, and a remaster's differs from the original's by a second or two.
    /// Comparing a file's measured length against <i>this</i> is what picked the
    /// 2015 remaster of <i>Off the Wall</i> over three earlier pressings that
    /// covered the track list equally well.
    /// </remarks>
    public TimeSpan? Length { get; set; }
}

/// <summary>Bytes on disk. One recording may have many.</summary>
public sealed class MediaFile
{
    public required MediaFileId Id { get; init; }

    /// <summary>Library-relative path. Unique: one row per file.</summary>
    public required string Path { get; set; }

    public RecordingId? RecordingId { get; set; }
    public Recording? Recording { get; set; }

    public required long SizeBytes { get; set; }
    public required DateTimeOffset LastModifiedUtc { get; set; }

    /// <summary>
    /// Hash of the file's bytes. Detects "has this file changed" cheaply, and
    /// nothing more — re-tagging a file changes it, while the audio is identical.
    /// </summary>
    public string? ContentHash { get; set; }

    /// <summary>
    /// MD5 of the audio packets as the container holds them, ignoring tags.
    /// </summary>
    /// <remarks>
    /// What makes "same audio, different tags" recognisable: another program's
    /// retag changes the size and mtime and leaves this, which is how the scan
    /// keeps a retagged file's answers and finds a moved one. Filled by the
    /// probe. Copied, not decoded, so two encodes of one recording differ.
    /// </remarks>
    public string? AudioHash { get; set; }

    /// <summary>Chromaprint fingerprint — cross-encoding identity, and the AcoustID lookup key.</summary>
    public string? Fingerprint { get; set; }

    /// <summary>
    /// The span <see cref="Fingerprint"/> was computed over.
    /// </summary>
    /// <remarks>
    /// Stored with it, never apart from it. A lookup takes both — the fingerprint
    /// covers only the leading two minutes, so duration is what separates a track
    /// from a twelve-minute extended mix that opens identically — which means a
    /// fingerprint kept without its duration cannot be used for anything and the
    /// column above would be write-only.
    /// </remarks>
    public TimeSpan? FingerprintDuration { get; set; }

    /// <summary>The AcoustID cluster this file's audio belongs to, once one is known.</summary>
    public AcoustId? AcoustId { get; set; }

    /// <summary>
    /// When AcoustID was last asked about this file — set even when the answer
    /// was "never heard of it".
    /// </summary>
    /// <remarks>
    /// This, not <see cref="AcoustId"/>, is what "files with no AcoustID yet"
    /// means. Selecting on a null identifier would re-fingerprint and re-ask
    /// about every unidentifiable file on every pass, forever, at a third of a
    /// second each: a library's worth of bootlegs and field recordings that
    /// AcoustID will never know, asked again every time. Recording that we asked
    /// makes the worklist shrink to empty instead.
    ///
    /// Kept as a timestamp rather than a flag so the question can be reopened
    /// deliberately — AcoustID's database grows, and "re-ask about everything
    /// last checked before six months ago" stays one indexed query.
    /// </remarks>
    public DateTimeOffset? AcoustIdCheckedUtc { get; set; }

    /// <summary>
    /// When the AcoustID was last confirmed present in the file's own tags.
    /// </summary>
    /// <remarks>
    /// Deliberately separate from <see cref="AcoustIdCheckedUtc"/>. "We know what
    /// this is" and "the file says what it is" are different facts, and keeping
    /// them apart is what lets a run with <c>Fonoteca:AllowFileMutation</c> off
    /// be a complete dry run: it fills in everything expensive, leaves this null,
    /// and the run after the flag is flipped writes the tags without spending a
    /// single request.
    /// </remarks>
    public DateTimeOffset? AcoustIdTaggedUtc { get; set; }

    /// <summary>
    /// When this file's fingerprint was last contributed <i>to</i> AcoustID.
    /// </summary>
    /// <remarks>
    /// The other direction from every other column here, and the only one
    /// recording something this application said rather than something it was
    /// told. It is written when a person submits the fingerprint bound to the
    /// recording MBID they filed the file under — never by a pass, for the
    /// reason <see cref="Fonoteca.Domain.Abstractions.IAcoustIdSubmission"/>
    /// states.
    ///
    /// It exists to keep the offer from repeating. Eligibility is "a person
    /// chose this file's recording", which is <see cref="IdentityDecidedUtc"/>
    /// being set — and that does not change when a submission is accepted,
    /// because the import happens out of band and nothing here polls for it.
    /// Without this column the same thirteen fingerprints are offered again on
    /// every visit to the album, and the count beside the button never falls.
    ///
    /// A resubmission is harmless at their end and this does not make it
    /// impossible, only unprompted: clearing the column is how somebody submits
    /// again, in the same spirit as the two decided stamps.
    /// </remarks>
    public DateTimeOffset? AcoustIdSubmittedUtc { get; set; }

    /// <summary>What the last identification attempt concluded. For display, not for the worklist.</summary>
    public AcoustIdOutcome AcoustIdOutcome { get; set; } = AcoustIdOutcome.NotAttempted;

    /// <summary>
    /// AcoustID's whole answer about this file, kept rather than thrown away.
    /// </summary>
    /// <remarks>
    /// <b>The evidence, which the catalogue used to record no trace of.</b>
    /// Identification stored its verdict and discarded the clusters it reached
    /// it from, so working out what 951 withheld files actually were meant
    /// re-asking AcoustID about every one of them — 951 turns at the rate limit
    /// to recover something the application had already been told. This column
    /// is that mistake not being made twice.
    ///
    /// Written by whatever asked: the identification pass, the enrichment pass,
    /// and the candidates endpoint when it finds this stale. The shape is the
    /// provider's own answer, flattened — clusters, scores, and the recording
    /// MBIDs each one links to — and deliberately not our ranking of it.
    /// A ranking is a rule, rules change, and a cache of a rule's output would
    /// go quietly wrong the moment one did.
    ///
    /// Stored as JSONB and read back by <c>AcoustIdEvidence</c>. Roughly a
    /// kilobyte a file, which is a hundred megabytes across a library of
    /// 100,000 and less after TOAST compresses it — against a lookup budget of
    /// one request per 340ms, that is not a close trade.
    /// </remarks>
    public string? AcoustIdMatchesJson { get; set; }

    /// <summary>
    /// When <see cref="AcoustIdMatchesJson"/> was taken.
    /// </summary>
    /// <remarks>
    /// Beside the payload rather than derived from
    /// <see cref="AcoustIdCheckedUtc"/>, which answers a different question: that
    /// one says when a verdict was last reached, and a verdict can be reached
    /// from a cached answer. Reading freshness off it would let a week-old
    /// answer look like it arrived a moment ago.
    /// </remarks>
    public DateTimeOffset? AcoustIdMatchesUtc { get; set; }

    /// <summary>
    /// The rendered candidate set for this file — both providers' answers, assembled.
    /// </summary>
    /// <remarks>
    /// A second cache rather than a bigger first one, because the two are
    /// somebody else's answer and <i>our</i> assembly of two answers, and they
    /// go stale for different reasons. This one costs up to six MusicBrainz
    /// recording lookups to build — the heaviest request this application makes,
    /// measured at 10.3 seconds cold — so it is filled the first time somebody
    /// opens the question rather than by a pass: pre-building it for every
    /// refused file would put thousands of gated requests inside a run to save a
    /// wait nobody may ever have.
    ///
    /// Holds a serialised <c>RecordingCandidatesResponse</c>, which is the exact
    /// document the endpoint answers with. Storing the wire shape is what keeps
    /// a cache hit a single read and a deserialise.
    /// </remarks>
    public string? RecordingCandidatesJson { get; set; }

    /// <summary>When <see cref="RecordingCandidatesJson"/> was assembled.</summary>
    public DateTimeOffset? RecordingCandidatesUtc { get; set; }

    /// <summary>
    /// When this file's recording was settled by a person, an agent or the
    /// provider that delivered it, if it ever was.
    /// </summary>
    /// <remarks>
    /// <b>A guard, not a display column.</b> Every worklist in this application
    /// is a timestamp being null, and every one of them is deliberately
    /// re-openable: <c>AcoustIdCheckedUtc</c> and <c>RecordingLookupUtc</c> are
    /// cleared by hand after a rule changes, so a library can be re-asked
    /// without re-fingerprinting. That is the right behaviour for an answer a
    /// rule produced and the wrong one for an answer a person produced — a
    /// re-ask would quietly overwrite the decision with the same refusal the
    /// person was answering, and there would be no trace that it had.
    ///
    /// So enrichment excludes rows carrying this, in the query and in the
    /// partial index behind it, and so does every open question. Clearing it is
    /// how a person changes their mind, and it has to be as deliberate as the
    /// decision was.
    ///
    /// <b>Identification reads <see cref="AcoustIdDecidedUtc"/> instead</b>
    /// (ADR 0011). A download names the recording, so this is set, but it says
    /// nothing about the audio, so that one is not, and the file is still
    /// fingerprinted. Every person's decision writes both.
    ///
    /// Separate from <see cref="AcoustIdOutcome"/> even though the outcome
    /// already names the two person-made verdicts, for the reason
    /// <see cref="AcoustIdTaggedUtc"/> is separate from
    /// <see cref="AcoustIdCheckedUtc"/>: the outcome says what was concluded and
    /// this says who is entitled to overwrite it, and folding them together
    /// would make the guard a list of enum values that grows every time an
    /// outcome is added.
    /// </remarks>
    public DateTimeOffset? IdentityDecidedUtc { get; set; }

    /// <summary>
    /// When a person or an agent settled this file's AcoustID question by hand,
    /// if one ever did — identification's guard, as
    /// <see cref="IdentityDecidedUtc"/> is everyone else's.
    /// </summary>
    /// <remarks>
    /// Split from <see cref="IdentityDecidedUtc"/> by ADR 0011, because one
    /// stamp gated two passes and a download settles only one of their
    /// questions: what the recording is, which the shop said, and not what the
    /// audio fingerprints to, which nobody has. Rather than stamp
    /// <c>AcoustIdCheckedUtc</c> on a file AcoustID was never asked about — a
    /// lie in the column that means "we asked" — the pass excludes this.
    /// </remarks>
    public DateTimeOffset? AcoustIdDecidedUtc { get; set; }

    /// <summary>
    /// When this file was last asked what recording it holds.
    /// </summary>
    /// <remarks>
    /// The enrichment worklist, and a timestamp rather than
    /// <c>RecordingId IS NULL</c> for exactly the reason
    /// <see cref="AcoustIdCheckedUtc"/> is not <c>AcoustId IS NULL</c>: a library
    /// contains audio AcoustID knows and MusicBrainz has since deleted, and
    /// keying the worklist on the answer re-asks about every one of them on every
    /// pass forever, at a third of a second each.
    /// </remarks>
    public DateTimeOffset? RecordingLookupUtc { get; set; }

    /// <summary>What the last enrichment attempt concluded. For display, not for the worklist.</summary>
    public EnrichmentOutcome EnrichmentOutcome { get; set; } = EnrichmentOutcome.NotAttempted;

    /// <summary>The edition this file came from, once one has been decided.</summary>
    public ReleaseId? ReleaseId { get; set; }
    public Release? Release { get; set; }

    /// <summary>Where on that edition — the disc, the position, the printed number.</summary>
    public TrackId? TrackId { get; set; }
    public Track? Track { get; set; }

    /// <summary>
    /// The album, when the edition could not be settled but the album could.
    /// </summary>
    /// <remarks>
    /// Set on its own only for <see cref="ReleaseAttributionOutcome.GroupOnly"/>,
    /// where the editions that fitted disagreed about which disc and position the
    /// music sits at. Naming one of them would write a track number the evidence
    /// contradicts, so the specific claim is dropped and the general one kept.
    /// Otherwise it mirrors the chosen release's group, so "everything on this
    /// album" is one query whether or not the pressing is known.
    /// </remarks>
    public ReleaseGroupId? ReleaseGroupId { get; set; }
    public ReleaseGroup? ReleaseGroup { get; set; }

    /// <summary>
    /// When a release was last decided for this file, answer or not.
    /// </summary>
    /// <remarks>
    /// The worklist column, for the reason <see cref="AcoustIdCheckedUtc"/> is:
    /// selecting on a null <see cref="ReleaseId"/> would re-ask about every
    /// unattributable file on every pass, and the files that fit nothing are
    /// exactly the ones whose candidate sets are largest and slowest to fetch.
    /// </remarks>
    public DateTimeOffset? ReleaseLookupUtc { get; set; }

    /// <summary>What the last attribution attempt concluded, and how firmly.</summary>
    public ReleaseAttributionOutcome AttributionOutcome { get; set; } =
        ReleaseAttributionOutcome.NotAttempted;

    /// <summary>
    /// How many other editions proved exactly as well as the one that did.
    /// </summary>
    /// <remarks>
    /// Zero when one edition proved, or none. Non-zero means several did, so none
    /// is claimed — recorded rather than dropped, because it is the only way a
    /// reviewer can tell "no pressing fits" from "several fit and nothing
    /// separates them" after the fact.
    /// </remarks>
    public int EditionAlternatives { get; set; }

    /// <summary>The disc number the file's own tags carry, as the attribution pass last read it.</summary>
    /// <remarks>
    /// The file's claim, not the catalogue's: a position is only ever the
    /// catalogue's through a proven pressing (<see cref="TrackId"/>). Read in the
    /// same save as <see cref="ReleaseLookupUtc"/>, which is its "we asked"
    /// stamp, and cleared with it when the scan sees the audio change. Null when
    /// the tag is absent or the file could not be read.
    /// </remarks>
    public int? TagDiscNumber { get; set; }

    /// <summary>The track number the file's own tags carry. See <see cref="TagDiscNumber"/>.</summary>
    public int? TagTrackNumber { get; set; }

    /// <summary>
    /// The tags a person set on this file, by field, as JSON: a value, or null
    /// for "this file carries none".
    /// </summary>
    /// <remarks>
    /// Rule 4: the catalogue's answer and a person's are different facts, so
    /// this sits beside every derived column rather than over one, and no scan
    /// or pass clears it. The tag write lays it over what the catalogue says,
    /// and it wins — over the catalogue, and over a tagger that changed the file
    /// since. See <c>PersonTags</c>.
    /// </remarks>
    public string? TagEditsJson { get; set; }

    /// <summary>Where the file stands in its folder's own order, from 1; null where the folder has none.</summary>
    /// <remarks>See <c>FolderOrder</c>. A place in the running order, not a track number.</remarks>
    public int? FolderPosition { get; set; }

    /// <summary>What the folder's own order says against the album's editions.</summary>
    public FolderOrderOutcome OrderOutcome { get; set; } = FolderOrderOutcome.NotChecked;

    /// <summary>
    /// When a person settled this file's album by hand, if one ever did.
    /// </summary>
    /// <remarks>
    /// <see cref="IdentityDecidedUtc"/>'s counterpart, and it exists for exactly
    /// the same reason. Clearing <see cref="ReleaseLookupUtc"/> by hand is the
    /// documented way to re-attribute a library after a rule change, and that
    /// one UPDATE would otherwise hand every answered component straight back to
    /// the rule that could not answer it — overwriting the decision with the
    /// same refusal the person was answering, leaving no trace that it had.
    ///
    /// So the attribution pass excludes rows carrying this, in its worklist and
    /// in the partial index behind it. Clearing it is how somebody changes their
    /// mind, and it has to be as deliberate as the decision was.
    /// </remarks>
    public DateTimeOffset? ReleaseDecidedUtc { get; set; }

    public AudioQuality? Quality { get; set; }

    public IntegrityState Integrity { get; set; } = IntegrityState.Unchecked;
    public DateTimeOffset? LastScannedUtc { get; set; }
    public DateTimeOffset? LastVerifiedUtc { get; set; }

    /// <summary>
    /// What the measure pass found in the audio — loudness, dynamic range, the
    /// bits really used, silence — or null where nothing could be measured.
    /// </summary>
    public AudioMeasurement? Measurement { get; set; }

    /// <summary>When the measure pass last asked, answer or not. A scan that sees the audio change clears it.</summary>
    public DateTimeOffset? MeasuredUtc { get; set; }

    /// <summary>
    /// The audio's level over time, which a client draws its seek bar from: the
    /// RMS amplitude against full scale, evenly spaced over the decoded length,
    /// a few hundred at most — or null where nothing was measured.
    /// </summary>
    /// <remarks>
    /// Filled by the same decode as <see cref="Measurement"/> and cleared with
    /// it, but a column of its own: every song list reads the measurement, and
    /// only Subsonic's <c>getWaveform</c> reads this.
    /// </remarks>
    public float[]? Waveform { get; set; }

    /// <summary>What Essentia heard — tempo and key — or null where it could not listen.</summary>
    public TempoAndKey? TempoAndKey { get; set; }

    /// <summary>When the analyse pass last asked Essentia, answer or not. A scan that sees the audio change clears it.</summary>
    public DateTimeOffset? TempoAndKeyMeasuredUtc { get; set; }

    /// <summary>
    /// What a neural network heard in the audio, as one vector, which
    /// <see cref="SonicSimilarity"/> compares — or null where it was not asked or could not listen.
    /// </summary>
    /// <remarks>
    /// A column of its own, never in a list projection, as <see cref="Waveform"/>:
    /// 1280 floats a row is not something a song list should read.
    /// </remarks>
    public float[]? Embedding { get; set; }

    /// <summary>Which model made <see cref="Embedding"/>. Vectors of two models are not comparable.</summary>
    public string? EmbeddingModel { get; set; }

    /// <summary>When the analyse pass last asked for an embedding, answer or not. A scan that sees the audio change clears it.</summary>
    public DateTimeOffset? EmbeddingMeasuredUtc { get; set; }
}

/// <summary>
/// What identification concluded about a file.
/// </summary>
/// <remarks>
/// Not the worklist — <c>AcoustIdCheckedUtc IS NULL</c> is. This exists so the
/// four ways of not being identified can be told apart when reporting: "nobody
/// has ever submitted this audio" invites submitting it, "two clusters were too
/// close to call" invites a human look, "nothing matched well enough" invites
/// looking at the audio itself, and "the decoder refused the file" invites
/// checking whether the file is intact. One null column answers none of those.
/// </remarks>
public enum AcoustIdOutcome
{
    NotAttempted = 0,

    /// <summary>A cluster cleared both the score threshold and the margin.</summary>
    Identified = 1,

    /// <summary>AcoustID has never heard this audio.</summary>
    Unknown = 2,

    /// <summary>Two clusters meant different audio and neither won clearly.</summary>
    Ambiguous = 3,

    /// <summary>The decoder could not produce a fingerprint at all.</summary>
    Unfingerprintable = 4,

    /// <summary>
    /// Something matched, but too weakly to write into a file.
    /// </summary>
    /// <remarks>
    /// Split out of <see cref="Ambiguous"/>, which used to mean both and so
    /// meant neither — and hid the proportions badly. When this was separated,
    /// what had been reported as 951 ambiguous files turned out to be 925
    /// clustering artefacts and 23 genuinely weak matches, which need opposite
    /// follow-ups: the first has a right answer a rule declined to pick, the
    /// second has no answer worth having. Old, noisy or sparsely-submitted audio
    /// lands here, and no margin will help it.
    ///
    /// Numbered after <see cref="Unfingerprintable"/> rather than beside its
    /// sibling because the column stores the number. Rows written before this
    /// existed still read <see cref="Ambiguous"/> until they are asked again.
    /// </remarks>
    BelowThreshold = 5,

    /// <summary>
    /// A person read the candidate set and chose which recording this is.
    /// </summary>
    /// <remarks>
    /// Not <see cref="Identified"/>, and the distinction is the point: that one
    /// means a rule cleared a score and a margin, and this one means it did not
    /// and somebody decided anyway. Reading them back as the same fact would
    /// lose the only thing that distinguishes an answer that can be recomputed
    /// from an answer that cannot — and would make a report of how well
    /// identification performs quietly count the files it failed on.
    ///
    /// Always accompanied by <see cref="MediaFile.IdentityDecidedUtc"/>, which
    /// is what actually protects the row.
    /// </remarks>
    IdentifiedByPerson = 6,

    /// <summary>
    /// A person read the candidate set and said none of it is this audio.
    /// </summary>
    /// <remarks>
    /// Distinct from <see cref="Unknown"/>, which is AcoustID never having heard
    /// the audio. Here AcoustID answered, offered recordings, and a person who
    /// listened to the file rejected all of them — which is a stronger claim
    /// than either the rule or the provider is in a position to make, and the
    /// only one that legitimately closes an <see cref="Ambiguous"/> or
    /// <see cref="BelowThreshold"/> question without an identity.
    /// </remarks>
    RejectedByPerson = 7,

    /// <summary>
    /// A person said this audio was never released, so nothing will ever place it.
    /// </summary>
    /// <remarks>
    /// The answer to a <i>folder</i> rather than to a file: somebody's own
    /// compilation — tracks pulled off YouTube, a mixtape, a rip of a set that
    /// was never issued as an album or a single. AcoustID has never heard it
    /// because nobody submitted it and nobody is going to, so
    /// <see cref="Unknown"/> is a question that stays open forever and re-asking
    /// spends a turn at the rate limit to be told the same thing again.
    ///
    /// Not <see cref="RejectedByPerson"/>, which is somebody who listened
    /// rejecting the candidates AcoustID <i>did</i> offer. Folding the two would
    /// make any count of "files a person listened to and turned down" quietly
    /// include a folder dismissed in one click, and this is the coarser claim by
    /// a wide margin.
    ///
    /// Written across all three outcomes at once, because the claim answers all
    /// three: no release, therefore no track, therefore nothing to identify
    /// against. <see cref="MediaFile.IdentityDecidedUtc"/> is what protects it.
    /// </remarks>
    Unreleased = 8,

    /// <summary>
    /// A person looked at what a pass decided and said it was wrong.
    /// </summary>
    /// <remarks>
    /// <b>The one refusal nothing refused.</b> Every other value here is a rule
    /// or a person answering an open question; this is a person <i>reopening</i>
    /// a closed one. It exists because a confident wrong answer is invisible:
    /// the files are identified, linked and filed, so they are on no worklist
    /// and no screen asks about them — a live album whose tracks AcoustID
    /// matched to the studio recordings of the same songs reads as a finished
    /// album until somebody plays it.
    ///
    /// <b>It is an open question, so it is in the worklist's own set.</b> That
    /// is the whole point: the folder comes back as something a person can
    /// answer by hand, which is the only thing that can answer it — the audio is
    /// genuinely not in AcoustID, or is in it under the wrong link, and neither
    /// is fixed by asking again.
    ///
    /// <b>No pass may answer it, and the mechanism is the stamps rather than
    /// this value.</b> Reopening deliberately leaves
    /// <see cref="MediaFile.AcoustIdCheckedUtc"/>,
    /// <see cref="MediaFile.RecordingLookupUtc"/> and
    /// <see cref="MediaFile.ReleaseLookupUtc"/> exactly as they were, because
    /// they record that the providers <i>were asked</i> — which stays true, and
    /// is what keeps all three passes off the file. Clearing them would hand the
    /// folder straight back to the rule that got it wrong, on the next run, with
    /// the same evidence and therefore the same answer.
    ///
    /// Not <see cref="RejectedByPerson"/>: that is somebody who read the
    /// candidates and turned them all down, and it is <i>settled</i>. This is
    /// unsettled by definition, and folding the two would make a folder waiting
    /// for an album read as one that has been dealt with.
    /// </remarks>
    ReopenedByPerson = 9,

    /// <summary>
    /// An agent chose which recording this is, through <c>/mcp</c>, on the owner's approval.
    /// </summary>
    /// <remarks>
    /// Not <see cref="IdentifiedByPerson"/>. The owner approved a tool call; nobody
    /// listened to the file, and "you decided this" and "an agent decided this"
    /// want different amounts of suspicion. Every by-a-person value has an agent
    /// twin for that reason, written by the same endpoint when the caller is
    /// <c>AgentCallerContext</c> — it is a claim about who decided, where the
    /// by-a-person values were a claim about whether a rule did.
    /// </remarks>
    IdentifiedByAgent = 10,

    /// <summary>An agent rejected every candidate. See <see cref="IdentifiedByAgent"/>.</summary>
    RejectedByAgent = 11,

    /// <summary>An agent said this folder was never released. See <see cref="IdentifiedByAgent"/>.</summary>
    UnreleasedByAgent = 12,

    /// <summary>
    /// An agent reopened a folder a pass decided. See <see cref="IdentifiedByAgent"/>.
    /// </summary>
    /// <remarks>An open question, like <see cref="ReopenedByPerson"/>, and in the worklist's set for the same reason.</remarks>
    ReopenedByAgent = 13,
}

/// <summary>
/// What enrichment concluded about a file.
/// </summary>
/// <remarks>
/// The sibling of <see cref="AcoustIdOutcome"/> and there for the same reason:
/// four ways of having no artist that invite four different follow-ups. "The
/// cluster names no recording" is a gap in AcoustID's links that submitting to
/// them would fix; "MusicBrainz has no such recording" is an MBID deleted
/// since AcoustID last saw it (a merged one is followed to the recording it
/// became); "the lookup failed" is transient and will retry.
/// One null <c>RecordingId</c> answers none of those, and on a library where
/// most files resolve, the ones that do not are the only interesting rows.
/// </remarks>
public enum EnrichmentOutcome
{
    NotAttempted = 0,

    /// <summary>Linked to a recording, with its artists.</summary>
    Linked = 1,

    /// <summary>
    /// AcoustID knows the audio but links it to no MusicBrainz recording.
    /// </summary>
    /// <remarks>
    /// Ordinary rather than broken. An AcoustID cluster is a fingerprint
    /// grouping; whether anybody has connected it to MusicBrainz is a separate
    /// act of curation, and plenty of clusters are waiting for one.
    /// </remarks>
    NoRecording = 2,

    /// <summary>The recording MBID exists in AcoustID but no longer in MusicBrainz.</summary>
    RecordingNotFound = 3,

    /// <summary>A provider did not answer. Stays on the worklist.</summary>
    LookupFailed = 4,

    /// <summary>
    /// A person named the recording, after the passes could not.
    /// </summary>
    /// <remarks>
    /// Not <see cref="Linked"/>, and the gap between them is real rather than
    /// bookkeeping: <c>Linked</c> promises "linked to a recording, <i>with its
    /// artists</i>", written by a pass that fetched the recording and ran
    /// <c>PrimaryCredits</c> over it. A person filing files under an album gets
    /// the recording's identity out of the release's track list and no artist
    /// graph at all — one release lookup covers thirty files, where enriching
    /// them properly is thirty recording lookups at the rate limit. So the
    /// catalogue knows what these files are and cannot yet say who played on
    /// them, and this is the value that says so.
    ///
    /// It also has to exist for the worklist to empty. The queue is
    /// <c>UnidentifiedOutcomes OR UnlinkedOutcomes</c>, so a file left at
    /// <see cref="NoRecording"/> keeps its place however confidently its identity
    /// was decided.
    /// </remarks>
    LinkedByPerson = 5,

    /// <summary>
    /// A person said this audio was never released. See
    /// <see cref="AcoustIdOutcome.Unreleased"/>, which is written with it.
    /// </summary>
    /// <remarks>
    /// The enrichment leg exists for the reason <see cref="LinkedByPerson"/>
    /// does: the queue is <c>UnidentifiedOutcomes OR UnlinkedOutcomes</c>, so a
    /// file left at <see cref="NoRecording"/> keeps its place on the worklist
    /// however firmly the folder it sits in was dismissed.
    /// </remarks>
    Unreleased = 6,

    /// <summary>
    /// An agent filed this file under an album. See <see cref="AcoustIdOutcome.IdentifiedByAgent"/>.
    /// </summary>
    /// <remarks>On the second enrichment worklist beside <see cref="LinkedByPerson"/>, which it has the same gap as.</remarks>
    LinkedByAgent = 7,

    /// <summary>An agent said this audio was never released. See <see cref="AcoustIdOutcome.IdentifiedByAgent"/>.</summary>
    UnreleasedByAgent = 8,

    /// <summary>
    /// The shop that delivered the file said which recording it is, at the
    /// moment it delivered it (ADR 0011).
    /// </summary>
    /// <remarks>
    /// A third authority beside a rule and a person: no threshold was cleared and
    /// nobody read a shortlist, so a report on either would miscount it as one of
    /// theirs. The artist graph is the shop's credits, written at download, so
    /// nothing goes on to fetch it.
    /// </remarks>
    LinkedByProvider = 9,
}

/// <summary>What was decided about a file, and how firmly.</summary>
public enum ReleaseAttributionOutcome
{
    /// <summary>Nothing has asked yet.</summary>
    NotAttempted = 0,

    /// <summary>
    /// The album is known and exactly one pressing of it is proven: every track
    /// within 100 ms, the track count the folder's, and nothing in the audio
    /// contradicting its medium. See <c>EditionProof</c>.
    /// </summary>
    Attributed = 1,

    /// <summary>
    /// Several editions fitted identically and agreed on where this track sits,
    /// so one was chosen by the stated tie-break and the rest counted.
    /// </summary>
    /// <remarks>
    /// No longer written: an edition is claimed only on proof, and two editions
    /// proving alike leave only the album (<see cref="GroupOnly"/>). Rows written
    /// before that still carry it until they are decided again.
    /// </remarks>
    AttributedAmbiguously = 2,

    /// <summary>
    /// The album is known and the pressing is not — none of its editions is
    /// proven, or more than one is, and naming one would be a claim the evidence
    /// does not make. The ordinary outcome.
    /// </summary>
    GroupOnly = 3,

    /// <summary>Releases existed, and none of them explained this file well enough.</summary>
    NoConfidentFit = 4,

    /// <summary>MusicBrainz holds no release containing this recording at all.</summary>
    NoCandidate = 5,

    /// <summary>The lookup did not answer. Transient; the file stays on the worklist.</summary>
    LookupFailed = 6,

    /// <summary>
    /// A person named the release, after the rule refused to.
    /// </summary>
    /// <remarks>
    /// Not <see cref="Attributed"/>, for the reason
    /// <see cref="AcoustIdOutcome.IdentifiedByPerson"/> is not
    /// <see cref="AcoustIdOutcome.Identified"/>: one means a fit cleared the
    /// coverage floor and the drift gate, the other means it did not and
    /// somebody decided anyway. Folded together, any report of how attribution
    /// performs would quietly count the components it failed on.
    /// </remarks>
    AttributedByPerson = 7,

    /// <summary>
    /// A person said none of the candidate releases is the one these files came from.
    /// </summary>
    /// <remarks>
    /// Distinct from <see cref="NoConfidentFit"/> in the same way
    /// <see cref="AcoustIdOutcome.RejectedByPerson"/> is from
    /// <see cref="AcoustIdOutcome.Unknown"/>: the rule declining to believe any
    /// candidate is weaker than a person who looked at them saying so. It closes
    /// the question, where the refusal leaves it open forever.
    /// </remarks>
    NoReleaseByPerson = 8,

    /// <summary>
    /// A person said these files came from no release at all. See
    /// <see cref="AcoustIdOutcome.Unreleased"/>, which is written with it.
    /// </summary>
    /// <remarks>
    /// Not <see cref="NoReleaseByPerson"/>: that is somebody reading a shortlist
    /// of real candidate editions and saying none of them is the one — a
    /// judgement about a component the pass formed. This is somebody saying no
    /// such edition exists anywhere, about a folder, without a candidate set
    /// having been offered at all.
    /// </remarks>
    Unreleased = 9,

    /// <summary>An agent named the release. See <see cref="AcoustIdOutcome.IdentifiedByAgent"/>.</summary>
    AttributedByAgent = 10,

    /// <summary>An agent said none of the candidate releases fits. See <see cref="AcoustIdOutcome.IdentifiedByAgent"/>.</summary>
    NoReleaseByAgent = 11,

    /// <summary>An agent said these files came from no release. See <see cref="AcoustIdOutcome.IdentifiedByAgent"/>.</summary>
    UnreleasedByAgent = 12,

    /// <summary>
    /// In the folder of an album, and on no edition of it MusicBrainz lists.
    /// </summary>
    /// <remarks>
    /// The folder is the album, so the file stays with it — a bonus track only a
    /// shop sold, or a recording AcoustID linked to a compilation instead. Held to
    /// the album (<c>ReleaseGroupId</c> is set) and not a question; kept apart
    /// from <see cref="GroupOnly"/> because "the album's editions print this" and
    /// "the folder says so" are different facts.
    /// </remarks>
    OnNoEdition = 13,

    /// <summary>
    /// The files' own track order contradicts an order every edition of the
    /// album agrees on. A question for a person; nothing is filed.
    /// </summary>
    OrderContradicted = 14,

    /// <summary>
    /// A person named the folder's album. The rule still proves the pressing
    /// inside it; the album itself is theirs and no pass replaces it.
    /// </summary>
    AlbumByPerson = 15,

    /// <summary>An agent named the folder's album. See <see cref="AlbumByPerson"/>.</summary>
    AlbumByAgent = 16,

    /// <summary>
    /// The shop that delivered the files said which album and which slot each
    /// is, at the moment it delivered them (ADR 0011). See
    /// <see cref="EnrichmentOutcome.LinkedByProvider"/>.
    /// </summary>
    AttributedByProvider = 17,
}

/// <summary>What the files' own order says against the album's editions.</summary>
/// <remarks>See <c>FolderOrder</c>, which decides it.</remarks>
public enum FolderOrderOutcome
{
    /// <summary>Not looked at: decided before the order was checked, or no album to check against.</summary>
    NotChecked = 0,

    /// <summary>An official edition prints these recordings in the files' own order.</summary>
    Corroborated = 1,

    /// <summary>Neither shown right nor shown wrong: the editions disagree, or share too little with the files.</summary>
    Uncorroborated = 2,

    /// <summary>The files carry no order of their own, and the order every edition agrees on is used.</summary>
    TakenFromEditions = 3,

    /// <summary>The files' tagged order reverses a pair every official edition holding both prints the other way.</summary>
    Contradicted = 4,
}

/// <summary>
/// The candidate albums for one refused component, kept rather than thrown away.
/// </summary>
/// <remarks>
/// <b>The evidence half of an attribution refusal, and the mistake
/// <c>MediaFile.AcoustIdMatchesJson</c> already exists because of, one pass
/// along.</b> The attribution pass browses every recording in a component,
/// fetches the track lists worth fetching and ranks the lot — then records the
/// verdict and discards the candidates. Putting that question back to a person
/// therefore meant doing all of it again from nothing: measured against a live
/// mirror, 30 browses plus 8 lookups, up to two minutes and 38 turns at the rate
/// limit, for an answer the application had already computed.
///
/// <b>Its own table, because its key is not a file.</b> Attribution's unit is a
/// component — a set of files that share a candidate set and are decided together
/// — and the component's identity is the one <see cref="MediaFile.ReleaseLookupUtc"/>
/// its files share. There is no row for that anywhere else, and stamping the
/// same document onto every file in a 59-file component would store it 59 times.
///
/// <b>Written only where somebody may ask.</b> A component the pass filed
/// confidently is not a question, so it gets no row; the table's size is the
/// number of open album questions, which on the target library is 117.
/// </remarks>
public sealed class ReleaseCandidateSet
{
    /// <summary>
    /// The component: the <see cref="MediaFile.ReleaseLookupUtc"/> its files share.
    /// </summary>
    /// <remarks>
    /// The key, and stored to whole microseconds like every other timestamp here
    /// — the value is written by the pass and read back by an endpoint, and a
    /// tick PostgreSQL rounded away is a component nobody can look up.
    /// </remarks>
    public required DateTimeOffset ComponentUtc { get; init; }

    /// <summary>
    /// The assembled document, as the endpoint answers with it.
    /// </summary>
    /// <remarks>
    /// The wire shape verbatim, for the reason <see cref="MediaFile.RecordingCandidatesJson"/>
    /// stores one: a cache hit is then a read and a deserialise, with no second
    /// type to keep in step with the first.
    /// </remarks>
    public required string DocumentJson { get; set; }

    /// <summary>
    /// How many files were waiting on this component when the document was built.
    /// </summary>
    /// <remarks>
    /// The staleness check, and it catches what a timestamp cannot. A component
    /// is a <i>set</i>, and the set moves under the document: a scan clears
    /// <see cref="MediaFile.ReleaseLookupUtc"/> on a file whose audio changed or moved,
    /// and a person answering part of a component takes files out of it. Every
    /// coverage figure in the document is computed against the set that existed
    /// when it was written, so a different count means the numbers describe a
    /// component that no longer exists — a miss, not a failure.
    /// </remarks>
    public required int Files { get; set; }

    /// <summary>When MusicBrainz was asked. Mirrors the document's own <c>AsOfUtc</c>.</summary>
    public required DateTimeOffset GatheredUtc { get; set; }
}

/// <summary>
/// The picture shown for one release, kept rather than fetched on every view.
/// </summary>
/// <remarks>
/// <b>A row with no bytes is not an answer, it is a stamp:</b> nobody had a
/// picture of this album when it was written. Without the row every page
/// showing that album would ask both sources again; treated as final, an album
/// whose sleeve reached the archive or the shop <i>after</i> that view would
/// never show one. So it expires — see <c>CatalogueEndpoints.CoverRetryAfter</c>
/// — and a row is still only written when a source answered, so an outage
/// retries at once rather than in a week.
///
/// <b>A row with bytes never expires</b>, whichever source found it. That is
/// rule 4: replacing a picture somebody is looking at, because a second source
/// later offered a different one, is the catalogue overruling a settled
/// question nobody asked it to reopen.
/// </remarks>
public sealed class ReleaseCover
{
    public required ReleaseId ReleaseId { get; init; }

    public byte[]? Bytes { get; set; }

    public string? MediaType { get; set; }

    /// <summary>Which archive image this is, when the archive is where it came from.</summary>
    public long? ArchiveImageId { get; set; }

    /// <summary>
    /// Which Qobuz album the picture came from, when Qobuz is where it came from.
    /// </summary>
    /// <remarks>
    /// The provenance, not just the source: a Qobuz cover is the one kind here
    /// chosen by <i>matching</i> rather than by an identifier, so the album it
    /// was taken from is the only thing that makes a wrong sleeve explicable
    /// after the fact. Bytes with neither this nor
    /// <see cref="ArchiveImageId"/> are a person's upload.
    /// </remarks>
    public string? QobuzAlbumId { get; set; }

    /// <summary>When the picture last changed; the ETag it is served under.</summary>
    public required DateTimeOffset SavedUtc { get; set; }
}

/// <summary>
/// An album's motion artwork — the looping video a shop shows in place of its
/// sleeve — kept until the tag write puts it beside the music.
/// </summary>
/// <remarks>
/// <b><see cref="ReleaseCover"/>'s shape, keyed on the album rather than an
/// edition</b>, because the source sells one video per record and the files
/// it is written beside are the album folder's.
///
/// <b>A row with no video is a stamp</b> saying the source was asked and
/// had none; it expires after <c>EnrichmentService.NothingFoundRetryAfter</c>.
/// <b>A row with one never expires.</b> An outage writes no row at all. The
/// square video only: the tall one is not kept (ADR 0014, amended 2026-10-15).
///
/// The provenance stays on the row, so a video matched by title can be traced
/// to the record it came from — the one kind here chosen by matching rather
/// than by an identifier.
/// </remarks>
public sealed class AlbumMotion
{
    public required ReleaseGroupId ReleaseGroupId { get; init; }

    /// <summary>The square video, H.264 in MP4.</summary>
    public byte[]? Square { get; set; }

    /// <summary>The shop's id for the record the videos came from.</summary>
    public string? AppleAlbumId { get; set; }

    /// <summary>The country whose shop answered.</summary>
    public string? Storefront { get; set; }

    /// <summary>How the record was recognised: barcode, another edition's barcode, or title.</summary>
    public string? MatchedBy { get; set; }

    /// <summary>When the source was last asked, or the videos last changed.</summary>
    public required DateTimeOffset SavedUtc { get; set; }
}

/// <summary>
/// An album's booklets — the archive's scanned pages and the shop's digital
/// booklet — kept until the tag write puts them beside the music.
/// </summary>
/// <remarks>
/// <b><see cref="AlbumMotion"/>'s rules, with the files in a table of their
/// own</b> because there can be thirty of them. A row with no files is a stamp
/// that expires after <c>EnrichmentService.NothingFoundRetryAfter</c>; a row
/// with any never expires; an outage writes no row.
/// </remarks>
public sealed class AlbumBooklet
{
    public required ReleaseGroupId ReleaseGroupId { get; init; }

    /// <summary>The edition the archive's pages are from — the provenance.</summary>
    public Mbid? ArchiveRelease { get; set; }

    /// <summary>The shop's album the digital booklets are from — matched, so the provenance matters.</summary>
    public string? QobuzAlbumId { get; set; }

    /// <summary>When the sources were last asked.</summary>
    public required DateTimeOffset SavedUtc { get; set; }

    /// <summary>
    /// When the last ask got no answer at all — an error, not "none". Such an
    /// album is still to do, and is asked after every album nobody has asked
    /// about, so one the archive can never answer cannot stand in front of
    /// new ones. Null once any answer is saved.
    /// </summary>
    public DateTimeOffset? FailedUtc { get; set; }

    public List<AlbumBookletFile> Files { get; init; } = [];
}

/// <summary>One file of an album's booklets: a scanned page, or a digital booklet.</summary>
public sealed class AlbumBookletFile
{
    public const string Archive = "archive";

    public const string Qobuz = "qobuz";

    public required ReleaseGroupId ReleaseGroupId { get; init; }

    /// <summary>From 1, the archive's pages in its order and then the shop's booklets.</summary>
    public required int Position { get; init; }

    /// <summary><see cref="Archive"/> or <see cref="Qobuz"/>.</summary>
    public required string Source { get; init; }

    /// <summary>The archive's image id, or the shop's id for the booklet.</summary>
    public required string SourceId { get; init; }

    public required string MediaType { get; init; }

    public required byte[] Bytes { get; init; }
}

/// <summary>
/// A recording's words, as LRCLIB holds them, kept until the tag write puts
/// them in its files (ADR 0016).
/// </summary>
/// <remarks>
/// <b><see cref="AlbumMotion"/>'s rules, keyed on the recording</b>, because
/// the words are the song's and every file of it gets them. A row with neither
/// text and not <see cref="Instrumental"/> is a stamp saying the source was
/// asked and had none; it expires after
/// <c>EnrichmentService.NothingFoundRetryAfter</c>. A row with words, or
/// marked instrumental, never expires. An outage writes no row.
/// </remarks>
public sealed class RecordingLyrics
{
    public required RecordingId RecordingId { get; init; }

    /// <summary>The words as LRC, a time before each line — what goes in the tag where there is any.</summary>
    public string? Synced { get; set; }

    /// <summary>The words without times.</summary>
    public string? Plain { get; set; }

    /// <summary>The source says the song has no words: an answer, not a miss.</summary>
    public bool Instrumental { get; set; }

    /// <summary>LRCLIB's id for the track that answered — the provenance, since the match is by name.</summary>
    public long? LrclibId { get; set; }

    /// <summary>How far the ask had to widen: "album", "any album" or "first artist".</summary>
    public string? MatchedBy { get; set; }

    /// <summary>When the source was last asked, or the words last changed.</summary>
    public required DateTimeOffset SavedUtc { get; set; }
}

/// <summary>
/// A picture a person chose for an artist, as bytes this catalogue holds.
/// </summary>
/// <remarks>
/// <b>Rule 4, and it is the whole reason this table exists rather than a
/// column.</b> <c>Artist.PortraitUrl</c> is what a provider answered; this is
/// what somebody handed the application instead, and folding the two would lose
/// the ability to go back to the provider's. Deleting the row is exactly that:
/// an undo, with the provider's picture underneath it unharmed.
///
/// <b>Only uploads live here, unlike <see cref="ReleaseCover"/>.</b> That table
/// holds fetched sleeves too, because a cover has no URL on the row to fall
/// back to and a fetch that found nothing still has to be remembered. Here the
/// row already carries both — <c>PortraitUrl</c> for the answer and
/// <c>PortraitLookupUtc</c> for the asking — so a second copy of a provider's
/// picture would be a cache with no question to answer.
///
/// The bytes are served under <see cref="SavedUtc"/> as an ETag, and written on
/// to the artist's shelf by the tag write, which is what makes them portable.
/// </remarks>
public sealed class ArtistImage
{
    public required ArtistId ArtistId { get; init; }

    /// <summary>
    /// Which picture this is, from <see cref="ArtistImageKind"/>.
    /// </summary>
    /// <remarks>
    /// Part of the key rather than a column beside two sets of bytes, so a third
    /// kind is a row rather than a migration — and so an artist with a banner
    /// and no portrait is one row rather than a half-empty one.
    /// </remarks>
    public required string Kind { get; init; }

    public required byte[] Bytes { get; set; }

    /// <summary>
    /// What to serve it as, and what names the file on the shelf.
    /// </summary>
    /// <remarks>
    /// Held to <c>FilePreview</c>'s raster allowlist on the way in, which is
    /// what keeps <c>image/svg+xml</c> out: an SVG is a document that runs
    /// script, and this is written into a library and served back.
    /// </remarks>
    public required string MediaType { get; set; }

    /// <summary>When the picture last changed; the ETag it is served under.</summary>
    public required DateTimeOffset SavedUtc { get; set; }
}

/// <summary>
/// A record a discovery source says an artist made, as that source stated it.
/// </summary>
/// <remarks>
/// <b>This is a question, not a catalogue entry, and the separate table is what
/// says so.</b> <see cref="Abstractions.IReleaseDiscovery"/> puts it in its own
/// words — a row from that seam is "this exists and you have not got it", which
/// a person reads on a shelf and acts on by searching. Written into
/// <see cref="ReleaseGroup"/> instead, as it was until this table existed, the
/// question becomes indistinguishable from a fact: it counts towards the
/// artist's discography, it is credited to them, and nothing can retract it.
/// Measured on this library before the change, <b>38,487 of 180,625 release
/// groups</b> were shop guesses wearing that shape.
///
/// <b>Every field the source stated is kept, including the ones nothing reads
/// yet.</b> <see cref="Barcode"/> is the one that matters most and the one the
/// old path discarded: it is the only identifier here that is not
/// provider-specific, so it is how a later pass recognises this record as one
/// MusicBrainz has since described — the recognition the old shape called a
/// one-way door. Discarding a field because no reader exists for it today is
/// exactly how an earlier pass stops a later one from learning anything.
///
/// <b>Nothing is filtered on the way in.</b> Whether a record is worth showing
/// — <c>Discography.IsGap</c>'s question, and
/// <c>EnrichmentService.MinimumTracksToOffer</c>'s — is a rule about these
/// rows, so it runs where the shelf is built. That is this codebase's standing
/// bargain, stated in <c>CLAUDE.md</c> as <i>what is cached is answers, never
/// rankings</i>, and it is what lets that rule change without re-asking a shop
/// about every artist in the catalogue.
///
/// <b>Keyed on <see cref="Source"/> and <see cref="SourceId"/>, never on a
/// title.</b> A shop retitles its own rows — "Mendelssohn &amp; Bruch: Violin
/// Concertos" and "Mendelssohn/Bruch: Violin Concertos (Bonus Track Version)"
/// are one album listed twice on this library's data — so a title-keyed upsert
/// mints a fresh row every time the wording moves, and each one arrives after
/// the baseline and is therefore marked wanted.
/// </remarks>
public sealed class DiscoveredRecord
{
    public required DiscoveredRecordId Id { get; init; }

    /// <summary>Who the source was asked about.</summary>
    public required ArtistId ArtistId { get; init; }

    public Artist? Artist { get; set; }

    /// <summary>Which source said so — <c>ReleaseDiscoverySources</c>' own name for it.</summary>
    public required string Source { get; init; }

    /// <summary>
    /// The source's own id for this record. Opaque, and meaningless to any other
    /// provider — but stable within this one, which is what makes the row
    /// updatable rather than re-minted.
    /// </summary>
    public required string SourceId { get; init; }

    /// <summary>As the source prints it, edition suffix and all.</summary>
    public required string Title { get; set; }

    public int? Year { get; set; }

    /// <summary>
    /// The UPC, where the source gave one. The join back to a MusicBrainz
    /// release — see the remarks on the type.
    /// </summary>
    public string? Barcode { get; set; }

    /// <summary>The sleeve, as the source serves it.</summary>
    /// <remarks>
    /// A URL rather than bytes, unlike <see cref="ReleaseCover"/>, and the
    /// difference is what the picture is for: a cover in the catalogue is served
    /// under an ETag to a page that may be looked at for years, where this is a
    /// thumbnail on a shelf of records nobody owns, fetched by the browser
    /// straight from the shop's own CDN. Storing bytes for a row that should
    /// disappear the moment somebody buys the record would be keeping the
    /// heaviest part of the answer longest.
    /// </remarks>
    public string? CoverUrl { get; set; }

    /// <summary>How many tracks the source says it has, or null where it did not say.</summary>
    public int? TrackCount { get; set; }

    /// <summary>Whether the source calls it hi-res, or null where the row predates the column.</summary>
    public bool? HiRes { get; set; }

    /// <summary>The best bit depth the source sells it in, or null where it did not say.</summary>
    public int? MaximumBitDepth { get; set; }

    /// <summary>The best sample rate the source sells it in, in kHz, or null where it did not say.</summary>
    public double? MaximumSamplingRate { get; set; }

    /// <summary>Somebody wants this record.</summary>
    /// <remarks>
    /// <see cref="ReleaseGroup.Monitored"/>'s counterpart for a record the
    /// catalogue does not hold, and a fact nothing can recompute for the same
    /// reason: a person set it.
    /// </remarks>
    public bool Monitored { get; set; }

    /// <summary>When a source first named this record.</summary>
    public required DateTimeOffset FoundUtc { get; init; }

    /// <summary>When a source last still named it.</summary>
    /// <remarks>
    /// Separate from <see cref="FoundUtc"/> because they answer different
    /// questions: the first is "is this new to us", which decides monitoring,
    /// and the second is "does the shop still list it", which is what lets a row
    /// the shop has dropped be recognised as stale rather than believed forever.
    /// </remarks>
    public DateTimeOffset SeenUtc { get; set; }
}

/// <summary>Result of decode-testing a file.</summary>
public enum IntegrityState
{
    Unchecked = 0,

    /// <summary>Decoded end to end with no errors.</summary>
    Intact = 1,

    /// <summary>Decoder reported errors — bad frames, truncation, CRC mismatch.</summary>
    Corrupt = 2,

    /// <summary>Shorter than its own header claims.</summary>
    Truncated = 3,

    /// <summary>Unreadable, or an unsupported container.</summary>
    Unreadable = 4,
}

/// <summary>A performer or other credited party.</summary>
public sealed class Artist
{
    public required ArtistId Id { get; init; }
    public required string Name { get; set; }

    /// <summary>"Beatles, The" — for sorting, distinct from display name.</summary>
    public string? SortName { get; set; }

    /// <summary>
    /// What to print when <see cref="Name"/> is not in Latin script.
    /// </summary>
    /// <remarks>
    /// MusicBrainz's own English alias, chosen by <see cref="LatinNames.Of"/>,
    /// and null for every artist whose name is already Latin — which is 3,029
    /// of this library's 3,051. Every reader resolves
    /// <c>LatinName ?? Name</c>, so a null is "their own name is fine" rather
    /// than a gap somebody has to fill.
    ///
    /// <b>Beside <see cref="Name"/> rather than over it.</b> Overwriting would
    /// have cost no read sites at all and was the tempting version; what it
    /// throws away is the one thing the catalogue is supposed to be — a record
    /// of what MusicBrainz says. It would also reach the tag writer, which
    /// would then rewrite a Japanese pressing's <c>ARTIST</c> frame on a
    /// display preference. A column is SQL-translatable, so the projections
    /// that could not call a helper can read <c>LatinName ?? Name</c> anyway.
    /// </remarks>
    public string? LatinName { get; set; }

    /// <summary>
    /// The other names MusicBrainz knows the artist by, as a JSON array, or
    /// null before the artist stage has asked.
    /// </summary>
    /// <remarks>
    /// How a shop's credit finds an artist MusicBrainz files under another
    /// name: Qobuz bills Koninklijk Concertgebouworkest as "Royal Concertgebouw
    /// Orchestra", its English alias. Rewritten whenever the artist is
    /// described. Read with <see cref="ArtistAliases"/>.
    /// </remarks>
    public string? AliasesJson { get; set; }

    public Mbid? Mbid { get; set; }

    /// <summary>Person, Group, Orchestra, Choir.</summary>
    public string? Type { get; set; }

    public string? Disambiguation { get; set; }

    /// <summary>ISO 3166-1 code of the country MusicBrainz primarily associates them with.</summary>
    public string? Country { get; set; }

    /// <summary>Male, female, non-binary. Set on people, absent on groups.</summary>
    public string? Gender { get; set; }

    /// <summary>Born, or formed.</summary>
    public int? BeganYear { get; set; }

    /// <summary>Died, or dissolved.</summary>
    public int? EndedYear { get; set; }

    /// <summary>
    /// Whether MusicBrainz says the life span is over.
    /// </summary>
    /// <remarks>
    /// Separate from <see cref="EndedYear"/> because it is a separate claim. A
    /// band everybody knows split up but nobody has dated carries the flag with
    /// no year; a page that reads the year alone reports them as still going.
    /// </remarks>
    public bool Ended { get; set; }

    /// <summary>
    /// MusicBrainz's curated genres, most-voted first, joined with ", ".
    /// </summary>
    /// <remarks>
    /// A delimited string rather than a table, which is
    /// <see cref="ReleaseGroup.SecondaryTypes"/>'s bargain and taken for the same
    /// reason: nothing queries them yet, and a join table for a field that is
    /// only ever printed is four files nobody reads. Faceting the artist list by
    /// genre is when this becomes a table.
    /// </remarks>
    public string? Genres { get; set; }

    /// <summary>
    /// When MusicBrainz was last asked about this artist.
    /// </summary>
    /// <remarks>
    /// <b>The worklist, and it is keyed on the asking rather than on the
    /// answer</b> — the same lesson <c>AcoustIdCheckedUtc</c>,
    /// <c>RecordingLookupUtc</c> and <c>ReleaseLookupUtc</c> each paid for
    /// separately. Keyed on <c>Country IS NULL</c> instead, every artist
    /// MusicBrainz holds no country for — every orchestra, every "Various
    /// Artists", every one-line credit for somebody's uncle — is re-asked about
    /// on every run forever, and the worklist never reaches empty.
    ///
    /// Set when the answer is "no such artist" too, which is also an answer.
    /// Left null only when the lookup did not happen: a transient failure keeps
    /// the row on the worklist, exactly as a failed enrichment keeps a file.
    /// </remarks>
    public DateTimeOffset? LookupUtc { get; set; }

    /// <summary>
    /// A picture of the artist, on somebody else's CDN.
    /// </summary>
    /// <remarks>
    /// Wikidata's <c>P18</c>, as a Wikimedia Commons <c>Special:FilePath</c>
    /// URL — the one thing in this catalogue that is neither a fact about the
    /// music nor a path on this disk. A URL rather than an image because the
    /// browser fetches it directly, the way it already fetches sleeves from the
    /// Cover Art Archive.
    ///
    /// Null is the ordinary answer, and how ordinary depends on who is being
    /// asked about: measured, 26% of the artists an album is billed to have no
    /// photograph anywhere, against <b>52% of the whole catalogue</b> — the
    /// second number being every session player, songwriter and small ensemble
    /// that a credit line drags in. The card falls back to an album and then to
    /// its monogram.
    /// </remarks>
    public string? PortraitUrl { get; set; }

    /// <summary>
    /// When a picture was last looked for.
    /// </summary>
    /// <remarks>
    /// <b>Keyed on the asking, and this is the fifth time.</b>
    /// <c>AcoustIdCheckedUtc</c>, <c>RecordingLookupUtc</c>,
    /// <c>ReleaseLookupUtc</c> and <see cref="LookupUtc"/> each paid for this
    /// separately. Keyed on <see cref="PortraitUrl"/> being null instead, the
    /// 73 artists in 307 that Wikidata holds no image for are asked about on
    /// every run forever and the worklist never empties.
    ///
    /// Separate from <see cref="LookupUtc"/> rather than folded into it, because
    /// they are two different services answering two different questions — and
    /// because the artists this catalogue already holds were all described
    /// before pictures existed. Sharing the stamp would mean re-asking
    /// MusicBrainz about 2,902 artists, at a turn each, to find out what they
    /// look like.
    /// </remarks>
    public DateTimeOffset? PortraitLookupUtc { get; set; }

    /// <summary>
    /// Somebody said they care about this artist, whatever the library holds.
    /// </summary>
    /// <remarks>
    /// <b>The one fact here that is not derived from anything.</b> Every other
    /// column on this row is an answer — from a credit line, from MusicBrainz,
    /// from Wikidata — and every artist in the catalogue is a byproduct of a
    /// file. This is the opposite: it comes from a person, nothing can
    /// recompute it, and a rescan of the whole library must never touch it.
    ///
    /// It is deliberately unrelated to what is held. An artist with two hundred
    /// tracks may be unfollowed — a session player a credit line dragged in —
    /// and a followed artist may have no files at all, which is the case the
    /// feature exists for and the one that breaks things: an artist with no
    /// recordings is dropped from the browse list, so following somebody new
    /// looks like it did nothing. <c>CatalogueEndpoints.GetArtists</c> keeps a
    /// followed artist whatever their track count.
    /// </remarks>
    public bool Followed { get; set; }

    /// <summary>
    /// When somebody first followed them, and what "new release" is measured from.
    /// </summary>
    /// <remarks>
    /// <b>The acquire shelf needs a line between their back catalogue and what
    /// they put out afterwards, and every other way of drawing it was wrong.</b>
    /// Monitoring used to be decided by whether <see cref="DiscographyLookupUtc"/>
    /// was null — a first browse laid the baseline, a later one marked what had
    /// turned up since. That stamp belongs to MusicBrainz, so the day a second
    /// source was asked about an artist MusicBrainz had already answered for, the
    /// shop's first real answer read as a hundred arrivals at once. Measured
    /// here: <b>1,224 rows across 28 followed artists, every one of them their
    /// whole Qobuz catalogue</b>, marked wanted in a single run.
    ///
    /// So the line is drawn from a fact about the <i>record</i> rather than about
    /// our worklist — see <c>Discography.IsNewRelease</c>. A record released at
    /// or after this date is one they made while somebody was watching; anything
    /// older is back catalogue however late we hear about it. That survives a
    /// source being added, fixed, re-browsed, rate-limited or failing, which is
    /// the whole class of event that produced the bug.
    ///
    /// <b>Set once and never cleared</b>, including on unfollow. Toggling the
    /// button twice must not move the line, and keeping the original date is what
    /// preserves the reading <see cref="Followed"/> already documents: unfollow
    /// for a year, re-follow, and that year's records are still new releases.
    ///
    /// Null on an artist nobody has followed, and on one followed before this
    /// column existed — both read as "no line drawn", which monitors nothing.
    /// Silence is the safe direction here: an unmarked record costs one click on
    /// their page, where a wrongly marked one costs the shelf.
    /// </remarks>
    public DateTimeOffset? FollowedUtc { get; set; }

    /// <summary>
    /// When MusicBrainz was last asked what this artist has released.
    /// </summary>
    /// <remarks>
    /// <b>Keyed on the asking, and this is the sixth time.</b>
    /// <c>AcoustIdCheckedUtc</c>, <c>RecordingLookupUtc</c>,
    /// <c>ReleaseLookupUtc</c>, <see cref="LookupUtc"/> and
    /// <see cref="PortraitLookupUtc"/> each paid for this separately. Keyed on
    /// "has this artist any credited release groups" instead, every artist
    /// MusicBrainz lists nothing for — and every one whose discography is
    /// genuinely empty — is browsed for again on every run forever.
    ///
    /// Separate from <see cref="Followed"/> rather than cleared by it, so that
    /// unfollowing and re-following does not spend the browse again, and so
    /// that the discography already fetched survives. Re-asking is the
    /// hand-written <c>UPDATE</c> this codebase already documents for
    /// <c>AcoustIdCheckedUtc</c>.
    ///
    /// Set when the answer is "nothing" too. Left null only when the lookup did
    /// not happen, so a transient outage retries and a real answer does not.
    /// </remarks>
    public DateTimeOffset? DiscographyLookupUtc { get; set; }

    /// <summary>
    /// The lead section of their English Wikipedia article, as plain text.
    /// </summary>
    /// <remarks>
    /// Somebody else's prose under CC BY-SA, so it never travels without
    /// <see cref="BiographyUrl"/>: the page credits the article it came from.
    /// Found through Wikidata, which holds the MusicBrainz id under <c>P434</c>
    /// and the article under its <c>enwiki</c> sitelink — so the lookup cannot
    /// be wrong about who, only silent.
    /// </remarks>
    public string? BiographyText { get; set; }

    /// <summary>The article <see cref="BiographyText"/> was taken from.</summary>
    public string? BiographyUrl { get; set; }

    /// <summary>
    /// When a biography was last looked for, answer or not. Rule 1: most
    /// session players have no article, and keyed on the text they would be
    /// re-asked about on every run.
    /// </summary>
    public DateTimeOffset? BiographyLookupUtc { get; set; }

    /// <summary>
    /// A wide photograph for the head of their page — TheAudioDB's fanart.
    /// </summary>
    /// <remarks>
    /// Looked up by MusicBrainz id, so like the portrait it cannot be of the
    /// wrong artist. Null is the ordinary answer and the page blurs the
    /// portrait instead.
    /// </remarks>
    public string? BannerUrl { get; set; }

    /// <summary>When a banner was last looked for, answer or not.</summary>
    public DateTimeOffset? BannerLookupUtc { get; set; }

    /// <summary>
    /// The artist's pages elsewhere, as MusicBrainz lists them: a JSON array of
    /// <c>{ "type", "url" }</c>, or null before the artist stage has asked.
    /// </summary>
    /// <remarks>
    /// Every type kept, because each is a way back to this artist by identity —
    /// a Discogs link carries the Discogs id a later source would look up.
    /// Rewritten whenever the artist is described. Read with
    /// <see cref="ArtistLinks"/>.
    /// </remarks>
    public string? LinksJson { get; set; }

    /// <summary>
    /// The <c>member of band</c> relations MusicBrainz states, both directions, as JSON; read with <see cref="ArtistMemberships"/>.
    /// </summary>
    public string? MembershipsJson { get; set; }

    /// <summary>
    /// When MusicBrainz was asked for the memberships: "we asked", stamped on "none" too.
    /// </summary>
    /// <remarks>
    /// Its own stamp, not <see cref="LookupUtc"/>: an artist described before the
    /// memberships were kept is already stamped, and widening a lookup is
    /// invisible to what is stamped. Asked when a client opens the artist, never
    /// by a sweep.
    /// </remarks>
    public DateTimeOffset? MembershipsLookupUtc { get; set; }

    /// <summary>
    /// What a person changed on the artist page, by field, as JSON.
    /// </summary>
    /// <remarks>
    /// <b>Rule 4, and the reason this is not written over the columns above.</b>
    /// Those are MusicBrainz's and Wikipedia's answers and a pass rewrites them;
    /// a person's answer lives here, where no pass writes, and wins wherever a
    /// field is present. A present field with a null value is an answer too —
    /// "this orchestra has no country" — which is why the shape is a map and
    /// not a row of nullable columns. Read and written by <see cref="PersonEdits"/>.
    /// </remarks>
    public string? EditsJson { get; set; }

    /// <summary>Billed credits — the printed credit line, with its order.</summary>
    public ICollection<ArtistCredit> Credits { get; init; } = [];

    /// <summary>
    /// Typed links: conductor, ensemble, composer, engineer.
    /// </summary>
    /// <remarks>
    /// The other half of "everything by this artist", and on a classical library
    /// the larger half — MusicBrainz bills a recording to its composer and puts
    /// everyone who played it here.
    /// </remarks>
    public ICollection<Relationship> Relationships { get; init; } = [];
}

/// <summary>
/// An artist's credit on something, with an ordered position and a join phrase.
/// </summary>
/// <remarks>
/// Not a plain many-to-many. "Miles Davis feat. John Coltrane" has an order and
/// the literal word "feat." between the names — collapsing that into a string
/// on the parent loses the ability to navigate to either artist, and collapsing
/// it into an unordered link loses the billing.
/// </remarks>
public sealed class ArtistCredit
{
    public required Guid Id { get; init; }

    public required ArtistId ArtistId { get; init; }
    public Artist? Artist { get; set; }

    /// <summary>Which entity this credits. Exactly one of these is set.</summary>
    public RecordingId? RecordingId { get; set; }

    public ReleaseId? ReleaseId { get; set; }
    public ReleaseGroupId? ReleaseGroupId { get; set; }

    /// <summary>Billing order, 0-based.</summary>
    public required int Position { get; set; }

    /// <summary>Text joining this credit to the next: " feat. ", " &amp; ", ", ".</summary>
    public string? JoinPhrase { get; set; }

    /// <summary>Name as credited here, when it differs from the artist's canonical name.</summary>
    public string? CreditedAs { get; set; }
}

/// <summary>
/// A heart a listener put on a song, an album, an artist or a composition.
/// </summary>
/// <remarks>
/// Standing intent about listening, which nothing can recompute, and a fact of
/// its own beside <see cref="Artist.Followed"/> and
/// <see cref="ReleaseGroup.Monitored"/>, which are intent about acquisition
/// (rule 4). <b>A song is loved on its recording</b>, so every copy shows it —
/// the album's, a best-of's, an upgrade's once it is filed under the same
/// recording — and on its file only where no recording is known (the owner's
/// choice), which is the song's heart once it is. Goes when what it loves
/// goes, except a recording a merge folds away and a download's own recording
/// or album MusicBrainz names, whose files carry it
/// (<c>CatalogueWriter.CarryLovesAsync</c>, <c>CarryAlbumLovesAsync</c>).
/// </remarks>
public sealed class Love
{
    public required Guid Id { get; init; }

    /// <summary>What is loved. Exactly one of these is set.</summary>
    public RecordingId? RecordingId { get; set; }

    public MediaFileId? MediaFileId { get; set; }
    public ReleaseGroupId? ReleaseGroupId { get; set; }
    public ArtistId? ArtistId { get; set; }

    /// <summary>A whole piece, as Subsonic's compositions list it.</summary>
    public WorkId? WorkId { get; set; }

    /// <summary>Whose heart it is (ADR 0018).</summary>
    /// <remarks>
    /// Null only on a heart given before there were accounts, which the first
    /// account claims when it is made, so no signed-in person ever sees one.
    /// </remarks>
    public Guid? AccountId { get; set; }

    public required DateTimeOffset LovedUtc { get; init; }
}

/// <summary>
/// The stars (1 to 5) a listener gave a song, an album or an artist.
/// </summary>
/// <remarks>
/// Standing intent like a <see cref="Love"/>, and kept the same way: a song is
/// rated on its recording, so every copy shows it, and on its file only where
/// no recording is known; one row per account per thing rated, changed in
/// place; carried with the hearts (<c>CatalogueWriter.CarryLovesAsync</c>).
/// Only the account's own is ever read, so there is no average: the library
/// has no owner, and a mean would show one account another's opinion.
/// </remarks>
public sealed class Rating
{
    public const int Lowest = 1;
    public const int Highest = 5;

    public required Guid Id { get; init; }

    /// <summary>What is rated. Exactly one of these is set.</summary>
    public RecordingId? RecordingId { get; set; }

    public MediaFileId? MediaFileId { get; set; }
    public ReleaseGroupId? ReleaseGroupId { get; set; }
    public ArtistId? ArtistId { get; set; }

    public required Guid AccountId { get; init; }

    public required int Value { get; set; }

    public required DateTimeOffset RatedUtc { get; set; }
}

/// <summary>
/// A typed link between two entities.
/// </summary>
/// <remarks>
/// This is what makes the non-performer credits queryable: composer, conductor,
/// engineer, producer, remixer, "is a cover of", "was sampled by". Without it,
/// that information can only live in a free-text tag, which is to say it cannot
/// be asked questions.
/// </remarks>
public sealed class Relationship
{
    public required Guid Id { get; init; }

    public required string SourceType { get; init; }
    public required Guid SourceId { get; init; }
    public required string TargetType { get; init; }
    public required Guid TargetId { get; init; }

    /// <summary>e.g. "composer", "conductor", "engineer", "cover-of".</summary>
    public required string Type { get; init; }

    /// <summary>Instrument or role qualifier, e.g. "trumpet", "assistant".</summary>
    public string? Attribute { get; set; }

    /*
     * Typed foreign keys beside the generic pair above.
     *
     * SourceType/SourceId and TargetType/TargetId are what make this table able
     * to link anything to anything; these are what make the common links
     * queryable. A join from Artists to Relationships cannot be written over a
     * bare Guid column, because the strongly-typed ids are value-converted and
     * EF translates no member access on them into SQL — so "every recording this
     * artist is linked to" would have to be evaluated on the client.
     *
     * One column per end that a browse query actually walks. Exactly one of
     * WorkId and RecordingId is set on the links this application writes, and
     * ArtistId is set on all of them.
     */

    public ArtistId? ArtistId { get; set; }
    public WorkId? WorkId { get; set; }
    public RecordingId? RecordingId { get; set; }
}

/// <summary>
/// One artist MusicBrainz links to a recording or a work, exactly as it states the link.
/// </summary>
/// <remarks>
/// <b>Not a <see cref="Relationship"/>, and the split is the point.</b> Those
/// rows are who a recording is browsable under — <c>PrimaryCredits</c> decides
/// them, and every one of them makes an artist row with a page. A producer, an
/// engineer or a session guitarist is a fact about the record and not a reason
/// to list somebody beside Beth Hart, so these name the artist by MBID and as
/// printed, and mint no artist row.
///
/// <b>Everything MusicBrainz states, conductors and composers included</b>, so
/// a page and the tag write read one list rather than stitching two together.
/// Replaced wholesale whenever the recording or the work is described.
/// </remarks>
public sealed class Contribution
{
    public required Guid Id { get; init; }

    /// <summary>The recording linked, or null when the link is on a work.</summary>
    public RecordingId? RecordingId { get; init; }

    /// <summary>The work linked, or null when the link is on a recording.</summary>
    public WorkId? WorkId { get; init; }

    /// <summary>MusicBrainz's relationship type: "producer", "engineer", "mix", "instrument", "vocal", "lyricist".</summary>
    public required string Type { get; init; }

    /// <summary>Its qualifiers, comma-separated: "violin", "lead vocals", "assistant", "co".</summary>
    public string? Attributes { get; init; }

    public Mbid? ArtistMbid { get; init; }

    /// <summary>The name as this link credits it.</summary>
    public required string Name { get; init; }

    /// <summary>Where MusicBrainz listed it, so a page prints the links in its order.</summary>
    public required int Position { get; init; }

    /// <summary>When the link began, as partial as MusicBrainz states it: "1962", "1962-05", "1974-04-08".</summary>
    /// <remarks>
    /// Text in <see cref="ReleaseDate"/>'s form rather than three columns: nothing
    /// sorts or filters on it in SQL. A player's dates are the session's, a
    /// composer's the years the piece was written.
    /// </remarks>
    public string? Begin { get; init; }

    public string? End { get; init; }

    /// <summary>Where the link came from: null for MusicBrainz, <see cref="AppleMusicClassical"/> for Apple's album page.</summary>
    /// <remarks>
    /// Apple's are performers on a recording MusicBrainz names none for, and
    /// the composers of the pieces it minted (ADR 0019). A describe replaces
    /// MusicBrainz's own and leaves Apple's — unless MusicBrainz now names a
    /// performer itself, when Apple's go: the two are never read together.
    /// </remarks>
    public string? Source { get; init; }

    /// <summary>The <see cref="Source"/> of a link read off Apple Music Classical.</summary>
    public const string AppleMusicClassical = "applemusicclassical";
}

/// <summary>
/// One link MusicBrainz states from a recording to something that is not a
/// person: the place it was recorded at, the area it was recorded in, the work
/// it performs.
/// </summary>
/// <remarks>
/// <see cref="Contribution"/>'s twin for everything that is not an artist, kept
/// apart so nothing reading credits meets a studio. Kept for its dates and its
/// name — "Abbey Road Studios: Studio 1", 1974-04-08 to 1974-04-09 — which is
/// what a classical album page prints as "performed". Replaced wholesale
/// whenever the recording is described.
/// </remarks>
public sealed class RecordingSession
{
    public required Guid Id { get; init; }

    public required RecordingId RecordingId { get; init; }

    /// <summary>MusicBrainz's relationship type: "recorded at", "recorded in", "performance", "mixed at".</summary>
    public required string Type { get; init; }

    /// <summary>The place's, area's or work's MBID.</summary>
    public Mbid? Mbid { get; init; }

    public required string Name { get; init; }

    /// <summary>As <see cref="Contribution.Begin"/>.</summary>
    public string? Begin { get; init; }

    public string? End { get; init; }

    public required int Position { get; init; }
}

/// <summary>A smart playlist: rules the library keeps an m3u of.</summary>
/// <remarks>
/// <b>The row holds the rules and where the file goes; only the file holds the
/// songs</b> (the owner's choice). Fonoteca works the rules out again after
/// anything that can change the answer — every release of
/// <c>LibraryWorkGate</c>, so every pass, undo, tag edit, download and answer
/// on Identify, and the end of every scan — and rewrites <see cref="Path"/>
/// where the text changed. An edit made to that file elsewhere is overwritten.
///
/// A <i>static</i> playlist has no row at all: it is an m3u in
/// <c>PlaylistFile.Folder</c> that no row names, and the file is the whole of
/// it.
/// </remarks>
public sealed class SmartPlaylist
{
    public const int NameLength = 200;

    public required PlaylistId Id { get; init; }

    public required string Name { get; set; }

    /// <summary>
    /// Library-relative path of the m3u, under <c>PlaylistFile.Folder</c>.
    /// Stored rather than derived from the name, so a rename knows which file
    /// was its own even after the naming rule changes.
    /// </summary>
    public required string Path { get; set; }

    /// <summary>The <see cref="SmartCriteria"/>, as <see cref="SmartRules.Serialize"/> writes them.</summary>
    public required string CriteriaJson { get; set; }

    /// <summary>
    /// The account whose hearts, plays and tags the rules read; null for a
    /// playlist made before it had one, which the next account to save it takes.
    /// </summary>
    /// <remarks>
    /// The m3u is one file for everybody, so those three need one person to
    /// belong to (the owner's choice). An account that is removed leaves the
    /// playlist asking of nobody, which none of those rules match.
    /// </remarks>
    public Guid? OwnerId { get; set; }

    public required DateTimeOffset CreatedUtc { get; init; }

    /// <summary>When the name or the rules last changed; part of what deals a random order.</summary>
    public required DateTimeOffset ChangedUtc { get; set; }
}

/// <summary>
/// The lead of the article <see cref="GenreArticles"/> names for one of
/// Fonoteca's genres, for a genre's page.
/// </summary>
/// <remarks>
/// Rule 1: <see cref="LookupUtc"/> is "we asked", stamped on an answer of "no
/// article" too, and a lookup that found nothing is asked again after a week.
/// <see cref="Title"/> is the article asked for, so changing a genre's
/// article in <see cref="GenreArticles"/> asks again with no hand-written
/// update.
/// </remarks>
public sealed class GenreDescription
{
    public required string Genre { get; init; }

    public required string Title { get; set; }

    /// <summary>The article's lead, plain text, as Wikipedia summarises it.</summary>
    public string? Text { get; set; }

    /// <summary>The article itself, which a page credits beside the text (CC BY-SA).</summary>
    public string? Url { get; set; }

    public required DateTimeOffset LookupUtc { get; set; }
}
