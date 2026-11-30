using Fonoteca.Domain.Catalogue;
using Fonoteca.Domain.Events;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Fonoteca.Data;

/// <summary>
/// The catalogue.
/// </summary>
/// <remarks>
/// Sized for 100k+ files from the start, which shows up in three places:
/// time-ordered v7 primary keys so inserts stay at the right edge of the index,
/// <c>pg_trgm</c> indexes for fuzzy title matching, and covering indexes on the
/// columns the scanner touches on every pass.
///
/// Identity's user tables live here too (ADR 0018), without its role tables, so a
/// heart can name its account in a foreign key.
/// </remarks>
public sealed class FonotecaDbContext(DbContextOptions<FonotecaDbContext> options)
    : IdentityUserContext<Account, Guid>(options)
{
    /// <summary>Whose hearts, tags, playlist folders and play queue this context sees.</summary>
    /// <remarks>
    /// Set by the Subsonic guard for the account it signed in. Every query of
    /// <see cref="Loves"/>, <see cref="Ratings"/>, <see cref="Tags"/>, <see cref="SongTags"/>,
    /// <see cref="PlaylistFolders"/>, <see cref="PlaylistPlacements"/> and
    /// <see cref="PlayQueues"/> and <see cref="Plays"/> are filtered by it, so a handler cannot show one person another's by
    /// forgetting a <c>Where</c>; code that moves them for everybody
    /// (<c>CatalogueWriter</c>, a playlist's rename) says
    /// <c>IgnoreQueryFilters</c>.
    /// </remarks>
    public Guid? AccountId { get; set; }

    public DbSet<ApiKey> ApiKeys => Set<ApiKey>();

    public DbSet<Work> Works => Set<Work>();
    public DbSet<Recording> Recordings => Set<Recording>();
    public DbSet<ReleaseGroup> ReleaseGroups => Set<ReleaseGroup>();
    public DbSet<Release> Releases => Set<Release>();
    public DbSet<Track> Tracks => Set<Track>();
    public DbSet<MediaFile> MediaFiles => Set<MediaFile>();
    public DbSet<Artist> Artists => Set<Artist>();
    public DbSet<ArtistCredit> ArtistCredits => Set<ArtistCredit>();
    public DbSet<Love> Loves => Set<Love>();
    public DbSet<Rating> Ratings => Set<Rating>();
    public DbSet<Tag> Tags => Set<Tag>();
    public DbSet<SongTag> SongTags => Set<SongTag>();
    public DbSet<PlaylistFolder> PlaylistFolders => Set<PlaylistFolder>();
    public DbSet<PlaylistPlacement> PlaylistPlacements => Set<PlaylistPlacement>();
    public DbSet<PlayQueue> PlayQueues => Set<PlayQueue>();
    public DbSet<Play> Plays => Set<Play>();
    public DbSet<DownloadJob> DownloadJobs => Set<DownloadJob>();
    public DbSet<Relationship> Relationships => Set<Relationship>();
    public DbSet<Contribution> Contributions => Set<Contribution>();
    public DbSet<RecordingSession> RecordingSessions => Set<RecordingSession>();
    public DbSet<DomainEvent> DomainEvents => Set<DomainEvent>();

    public DbSet<ReleaseCandidateSet> ReleaseCandidateSets => Set<ReleaseCandidateSet>();
    public DbSet<ReleaseCover> ReleaseCovers => Set<ReleaseCover>();
    public DbSet<AlbumMotion> AlbumMotions => Set<AlbumMotion>();
    public DbSet<GenreDescription> GenreDescriptions => Set<GenreDescription>();
    public DbSet<AlbumBooklet> AlbumBooklets => Set<AlbumBooklet>();
    public DbSet<AlbumBookletFile> AlbumBookletFiles => Set<AlbumBookletFile>();
    public DbSet<RecordingLyrics> RecordingLyrics => Set<RecordingLyrics>();
    public DbSet<DiscoveredRecord> DiscoveredRecords => Set<DiscoveredRecord>();
    public DbSet<ArtistImage> ArtistImages => Set<ArtistImage>();
    public DbSet<SmartPlaylist> SmartPlaylists => Set<SmartPlaylist>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<WorkId>().HaveConversion<WorkIdConverter>();
        configurationBuilder.Properties<RecordingId>().HaveConversion<RecordingIdConverter>();
        configurationBuilder.Properties<ReleaseGroupId>().HaveConversion<ReleaseGroupIdConverter>();
        configurationBuilder.Properties<ReleaseId>().HaveConversion<ReleaseIdConverter>();
        configurationBuilder.Properties<TrackId>().HaveConversion<TrackIdConverter>();
        configurationBuilder.Properties<MediaFileId>().HaveConversion<MediaFileIdConverter>();
        configurationBuilder.Properties<ArtistId>().HaveConversion<ArtistIdConverter>();
        configurationBuilder.Properties<DiscoveredRecordId>()
            .HaveConversion<DiscoveredRecordIdConverter>();
        configurationBuilder.Properties<PlaylistId>().HaveConversion<PlaylistIdConverter>();
        configurationBuilder.Properties<Mbid>().HaveConversion<MbidConverter>();
        configurationBuilder.Properties<AcoustId>().HaveConversion<AcoustIdConverter>();

        base.ConfigureConventions(configurationBuilder);
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        // Trigram matching. Titles arrive misspelled, differently punctuated and
        // differently transliterated; exact equality finds almost nothing, and
        // LIKE '%x%' cannot use a B-tree. pg_trgm is what makes fuzzy title
        // lookup usable at this row count.
        builder.HasPostgresExtension("pg_trgm");

        builder.Entity<Work>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Title).HasMaxLength(1000).IsRequired();
            e.Property(x => x.LatinTitle).HasMaxLength(1000);
            e.Property(x => x.Type).HasMaxLength(100);
            e.Property(x => x.Languages).HasMaxLength(200);
            e.Property(x => x.Key).HasMaxLength(100);
            e.HasIndex(x => x.DescribedUtc);
            e.HasIndex(x => x.Mbid).IsUnique().HasFilter("\"Mbid\" IS NOT NULL");
            e.HasIndex(x => x.Title).HasMethod("gin").HasOperators("gin_trgm_ops");

            // Apple's ids are slugs: "ludwig-van-beethoven-1770-pp27".
            e.Property(x => x.AppleWorkId).HasMaxLength(200);
            e.HasIndex(x => x.AppleWorkId).IsUnique().HasFilter("\"AppleWorkId\" IS NOT NULL");

            // Set null: a parent is minted from a stub and owns nothing, so
            // losing it must not take its movements with it.
            e.HasOne(x => x.Parent)
                .WithMany()
                .HasForeignKey(x => x.ParentId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<Recording>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Title).HasMaxLength(1000).IsRequired();
            e.Property(x => x.Isrc).HasMaxLength(20);
            e.Property(x => x.Isrcs).HasMaxLength(1000);
            e.Property(x => x.Genres).HasMaxLength(1000);
            e.Property(x => x.WorkSource).HasMaxLength(50);

            // The recording stage's worklist reads this.
            e.HasIndex(x => x.DescribedUtc);
            e.HasIndex(x => x.Mbid).IsUnique().HasFilter("\"Mbid\" IS NOT NULL");
            e.HasIndex(x => x.Title).HasMethod("gin").HasOperators("gin_trgm_ops");
            e.HasOne(x => x.Work)
                .WithMany(w => w.Recordings)
                .HasForeignKey(x => x.WorkId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<ReleaseGroup>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Title).HasMaxLength(1000).IsRequired();
            e.Property(x => x.PrimaryType).HasMaxLength(100);
            e.Property(x => x.SecondaryTypes).HasMaxLength(500);
            e.Property(x => x.ReviewUrl).HasMaxLength(1000);
            e.Property(x => x.Genres).HasMaxLength(1000);
            e.Property(x => x.GenresSource).HasMaxLength(50);
            e.Property(x => x.EditsJson).HasColumnType("jsonb");
            e.Property(x => x.AppleClassicalAlbumId).HasMaxLength(50);
            e.Property(x => x.TagFolder).HasMaxLength(4096);
            e.HasIndex(x => x.Mbid).IsUnique().HasFilter("\"Mbid\" IS NOT NULL");
            e.HasIndex(x => x.TagFolder).IsUnique().HasFilter("\"TagFolder\" IS NOT NULL");
            e.HasIndex(x => x.Title).HasMethod("gin").HasOperators("gin_trgm_ops");
        });

        builder.Entity<Release>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Title).HasMaxLength(1000).IsRequired();
            e.Property(x => x.Country).HasMaxLength(10);
            e.Property(x => x.Label).HasMaxLength(500);
            e.Property(x => x.CatalogNumber).HasMaxLength(200);
            e.Property(x => x.Barcode).HasMaxLength(50);
            e.Property(x => x.Status).HasMaxLength(50);
            e.Property(x => x.Disambiguation).HasMaxLength(1000);
            e.Property(x => x.MediumFormats).HasMaxLength(200);
            e.Property(x => x.Asin).HasMaxLength(20);
            e.Property(x => x.Script).HasMaxLength(10);
            e.Property(x => x.EditsJson).HasColumnType("jsonb");
            e.HasIndex(x => x.Mbid).IsUnique().HasFilter("\"Mbid\" IS NOT NULL");
            e.HasIndex(x => x.Barcode);
            e.HasIndex(x => x.DescribedUtc);
            e.HasIndex(x => x.Title).HasMethod("gin").HasOperators("gin_trgm_ops");
            e.HasOne(x => x.ReleaseGroup)
                .WithMany(g => g.Releases)
                .HasForeignKey(x => x.ReleaseGroupId)
                .OnDelete(DeleteBehavior.SetNull);

            // Three columns rather than a date, because MusicBrainz dates plenty
            // of releases to a year alone and a `date` can hold none of them —
            // the old DateOnly column silently discarded every year-only release,
            // which in this library is about half of them. `Released` is the
            // view over the three and belongs to the domain, not the schema.
            e.Ignore(x => x.Released);
            e.HasIndex(x => x.ReleasedYear);
        });

        builder.Entity<Track>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Title).HasMaxLength(1000);
            e.Property(x => x.Number).HasMaxLength(50);
            e.Property(x => x.MediumTitle).HasMaxLength(1000);
            e.Property(x => x.MediumFormat).HasMaxLength(100);
            e.HasOne(x => x.Release)
                .WithMany(r => r.Tracks)
                .HasForeignKey(x => x.ReleaseId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Recording)
                .WithMany(r => r.Tracks)
                .HasForeignKey(x => x.RecordingId)
                .OnDelete(DeleteBehavior.Cascade);

            // A release cannot have two tracks in the same slot.
            e.HasIndex(x => new { x.ReleaseId, x.DiscNumber, x.Position }).IsUnique();
        });

        builder.Entity<MediaFile>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.TagEditsJson).HasColumnType("jsonb");

            // One row per file on disk, enforced by the database rather than by
            // the scanner remembering to check.
            e.Property(x => x.Path).HasMaxLength(4096).IsRequired();
            e.HasIndex(x => x.Path).IsUnique();

            e.Property(x => x.ContentHash).HasMaxLength(128);
            e.Property(x => x.AudioHash).HasMaxLength(128);

            // JSONB rather than text, for the reason DomainEvents.PayloadJson is:
            // the column is opaque to the application's queries today, and being
            // able to ask a question of it later — "which files did AcoustID name
            // this recording for" — should not need a migration to become
            // possible. It also compresses, which matters at a kilobyte a row.
            e.Property(x => x.AcoustIdMatchesJson).HasColumnType("jsonb");
            e.Property(x => x.RecordingCandidatesJson).HasColumnType("jsonb");

            // Dedupe reads these constantly, so both are indexed. AudioHash is
            // the exact-duplicate path (same audio packets, different tags);
            // Fingerprint is the cross-encoding path.
            e.HasIndex(x => x.AudioHash).HasFilter("\"AudioHash\" IS NOT NULL");
            e.HasIndex(x => x.ContentHash).HasFilter("\"ContentHash\" IS NOT NULL");

            e.HasIndex(x => x.RecordingId);

            // The rescan predicate: "files not looked at since <time>".
            e.HasIndex(x => x.LastScannedUtc);
            e.HasIndex(x => x.Integrity);

            // The identification worklist, and it is partial on purpose. The
            // predicate is the entire selectivity, and — unlike every other index
            // here — this one is meant to shrink to nothing: once the library has
            // been identified, "what is left" is the empty set, and a full index
            // over a column that is non-null for 99% of 100,000 rows would be
            // 99% dead weight rewritten on every pass.
            //
            // Note the two-argument HasIndex: it declares a *named* index.
            // `HasIndex(x => x.Id).HasDatabaseName(...)` twice does not produce
            // two indexes — EF keys them by property list, so the second call
            // returns the first builder and quietly renames it and replaces its
            // filter. The worklist index then never reaches the migration, and
            // nothing says so.
            // The second half of the filter is the person guard. Clearing
            // AcoustIdCheckedUtc by hand is the documented way to re-ask a whole
            // library after a rule change, and without this that same UPDATE
            // would sweep up every file somebody had already answered and hand
            // it back to the rule that could not answer it.
            e.HasIndex(x => x.Id, "IX_MediaFiles_AcoustIdPending")
                .HasFilter("\"AcoustIdCheckedUtc\" IS NULL AND \"AcoustIdDecidedUtc\" IS NULL");

            // Identified, but the file itself does not say so yet — exactly what
            // a run with Fonoteca:AllowFileMutation off leaves behind. The run
            // after the flag is flipped finds its work through this, and so costs
            // no lookups at all.
            e.HasIndex(x => x.Id, "IX_MediaFiles_AcoustIdUntagged")
                .HasFilter("\"AcoustId\" IS NOT NULL AND \"AcoustIdTaggedUtc\" IS NULL");

            // Not unique, and that is the point: two encodings of one track
            // legitimately share a cluster. That is the dedupe signal, not a
            // conflict — it is the cross-encoding half Fingerprint hints at and
            // this answers exactly.
            e.HasIndex(x => x.AcoustId).HasFilter("\"AcoustId\" IS NOT NULL");

            // The enrichment worklist: identified, but nobody has asked yet what
            // recording that identity names. Partial and named for the same two
            // reasons as the pair above — it is meant to shrink to nothing, and a
            // third unnamed HasIndex on Id would silently replace one of them.
            e.HasIndex(x => x.Id, "IX_MediaFiles_RecordingPending")
                .HasFilter(
                    "\"AcoustId\" IS NOT NULL AND \"RecordingLookupUtc\" IS NULL "
                    + "AND \"IdentityDecidedUtc\" IS NULL");

            // The attribution worklist. Fourth named partial index on Id, and the
            // naming matters here for the same reason it did for the other three.
            // An album named by hand (15, 16) stays on it: the album is the
            // person's, which pressing it is remains the rule's to prove.
            e.HasIndex(x => x.Id, "IX_MediaFiles_ReleasePending")
                .HasFilter(
                    "\"RecordingId\" IS NOT NULL AND \"ReleaseLookupUtc\" IS NULL "
                    + "AND (\"ReleaseDecidedUtc\" IS NULL OR \"AttributionOutcome\" IN (15, 16))");

            // "Everything on this album" has to be one indexed read whether or
            // not the pressing was decided, so both links are indexed.
            e.HasIndex(x => x.ReleaseId);
            e.HasIndex(x => x.ReleaseGroupId);

            e.HasOne(x => x.Recording)
                .WithMany(r => r.Files)
                .HasForeignKey(x => x.RecordingId)
                .OnDelete(DeleteBehavior.SetNull);

            // SetNull throughout: losing a release must not take the files with
            // it. They are still on disk, still identified, and still worth
            // re-attributing — a cascade here would delete somebody's library
            // because a MusicBrainz edit merged two pressings.
            e.HasOne(x => x.Release)
                .WithMany(r => r.Files)
                .HasForeignKey(x => x.ReleaseId)
                .OnDelete(DeleteBehavior.SetNull);

            e.HasOne(x => x.ReleaseGroup)
                .WithMany(g => g.Files)
                .HasForeignKey(x => x.ReleaseGroupId)
                .OnDelete(DeleteBehavior.SetNull);

            e.HasOne(x => x.Track)
                .WithMany()
                .HasForeignKey(x => x.TrackId)
                .OnDelete(DeleteBehavior.SetNull);

            // Quality travels with the file and is never queried independently,
            // so it maps to columns on the same row rather than a join.
            e.ComplexProperty(x => x.Quality, q =>
            {
                q.IsRequired(false);
                q.Property(p => p.Codec).HasMaxLength(50);
            });

            // The measurement likewise: read with the file, never on its own.
            e.ComplexProperty(x => x.Measurement, m => m.IsRequired(false));

            e.ComplexProperty(x => x.TempoAndKey, t =>
            {
                t.IsRequired(false);
                t.Property(p => p.Key).HasMaxLength(10);
                t.Property(p => p.Scale).HasMaxLength(10);
            });

            // The measure pass's worklist.
            e.HasIndex(x => x.MeasuredUtc);
            e.HasIndex(x => x.TempoAndKeyMeasuredUtc);
            e.HasIndex(x => x.EmbeddingMeasuredUtc);
            e.Property(x => x.EmbeddingModel).HasMaxLength(100);
        });

        builder.Entity<Artist>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).HasMaxLength(1000).IsRequired();
            e.Property(x => x.SortName).HasMaxLength(1000);
            e.Property(x => x.LatinName).HasMaxLength(1000);
            e.Property(x => x.Type).HasMaxLength(100);
            e.Property(x => x.Disambiguation).HasMaxLength(1000);
            e.Property(x => x.Country).HasMaxLength(10);
            e.Property(x => x.Gender).HasMaxLength(100);
            e.Property(x => x.Genres).HasMaxLength(1000);

            // A Commons filename is capped at 240 bytes and arrives
            // percent-encoded, so three times that plus the Special:FilePath
            // prefix is the real bound. The provider drops anything longer
            // rather than let a URL nobody will ever click roll back the stamp
            // that stops it being asked for again — Genres' lesson.
            e.Property(x => x.PortraitUrl).HasMaxLength(1000);
            e.Property(x => x.BiographyUrl).HasMaxLength(1000);
            e.Property(x => x.BannerUrl).HasMaxLength(1000);
            e.Property(x => x.LinksJson).HasColumnType("jsonb");
            e.Property(x => x.MembershipsJson).HasColumnType("jsonb");
            e.Property(x => x.AliasesJson).HasColumnType("jsonb");
            e.Property(x => x.EditsJson).HasColumnType("jsonb");
            e.HasIndex(x => x.Mbid).IsUnique().HasFilter("\"Mbid\" IS NOT NULL");
            e.HasIndex(x => x.Name).HasMethod("gin").HasOperators("gin_trgm_ops");

            // The artist filter searches this beside Name, so it wants the same
            // index. Not partial, although it is null for 3,029 of 3,051 rows:
            // a trigram GIN index stores nothing for a null anyway, and the
            // filter would have to be repeated in the query verbatim for
            // PostgreSQL to use it.
            e.HasIndex(x => x.LatinName).HasMethod("gin").HasOperators("gin_trgm_ops");
            e.HasIndex(x => x.SortName);

            // The enrichment pass's third worklist: artists nobody has asked
            // MusicBrainz about. Partial, because it is only ever queried for
            // the nulls and the whole point is that it empties — a full index
            // would grow to every artist in the library to answer a question
            // that ends up returning nothing.
            // Both of these are partial indexes on the same column, and the
            // *named* overload is what makes them two indexes rather than one.
            // `HasIndex(x => x.Id)` returns the builder for the index on that
            // property set — call it twice and the second does not add
            // anything, it reconfigures the first. The migration generated
            // against the unnamed form opened with
            // `DropIndex("IX_Artists_Unasked")` and never recreated it: the
            // artist worklist would have quietly lost its index while the new
            // one looked like it had been added.
            e.HasIndex(x => x.Id, "IX_Artists_Unasked")
                .HasFilter("\"LookupUtc\" IS NULL AND \"Mbid\" IS NOT NULL");

            // The enrichment pass's fifth worklist: artists whose discography
            // has never been fetched, plus followed ones whose fetch has gone
            // stale.
            //
            // <b>`"Followed"` came out of the filter when the worklist widened
            // to the whole catalogue, and leaving it in would have been the
            // dead-index bug below a second time.</b> The predicate is now
            // satisfied by an unfollowed artist with a null stamp — precisely a
            // row the old filter excluded — so the index could not have served
            // the query it is named for. What stays in the filter is the one
            // clause still conjunct across both arms of the OR.
            //
            // <b>It pays nothing until the backlog is browsed, and that is the
            // state it is for.</b> While most of the catalogue is unstamped the
            // predicate matches almost every row, so PostgreSQL rightly seq
            // scans and this index is not chosen — measured on the real table at
            // 2,977 of 3,004 unstamped. Modelled at the steady state instead —
            // 27 unstamped, which is what the table looks like once the pass has
            // run — the planner picks it unforced: a `BitmapOr` of two `Bitmap
            // Index Scan`s with `Index Cond: ("DiscographyLookupUtc" IS NULL)`,
            // the indexed column a genuine search key. So the index is dormant
            // rather than dead, and the run that makes it worth having is the
            // one that fills the column.
            //
            // The filter excludes nothing today, every artist here having an
            // MBID. It is kept because it stays *true* of the worklist, costs
            // nothing, and an artist minted from a credit line with no MBID is
            // ordinary — the day one exists this index already declines it.
            //
            // <b>The stamp is the indexed column and only the conjuncts are in
            // the filter, and that is not cosmetic.</b> This worklist stopped
            // being "never asked" when monitoring arrived and became "never
            // asked OR asked too long ago" — and a partial index whose filter
            // says `"DiscographyLookupUtc" IS NULL` cannot serve that query at
            // all, because the OR admits exactly the rows the filter excludes.
            // Measured against the real database with `enable_seqscan = off`,
            // PostgreSQL refused to consider the old index even when forced and
            // fell back to a bitmap scan over `IX_Artists_Mbid` — an index whose
            // own comment claimed to serve a worklist it could not. Filtering on
            // what stayed conjunct and indexing what moved into the OR is what
            // makes it usable again.
            e.HasIndex(x => x.DiscographyLookupUtc, "IX_Artists_Unbrowsed")
                .HasFilter("\"Mbid\" IS NOT NULL");
        });

        builder.Entity<Love>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasOne<Recording>().WithMany().HasForeignKey(x => x.RecordingId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<MediaFile>().WithMany().HasForeignKey(x => x.MediaFileId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<ReleaseGroup>().WithMany().HasForeignKey(x => x.ReleaseGroupId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Artist>().WithMany().HasForeignKey(x => x.ArtistId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Work>().WithMany().HasForeignKey(x => x.WorkId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Account>().WithMany().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Cascade);
            e.HasQueryFilter(x => x.AccountId == AccountId);
            e.HasIndex(x => new { x.AccountId, x.RecordingId }).IsUnique().HasFilter("\"RecordingId\" IS NOT NULL");
            e.HasIndex(x => new { x.AccountId, x.MediaFileId }).IsUnique().HasFilter("\"MediaFileId\" IS NOT NULL");
            e.HasIndex(x => new { x.AccountId, x.ReleaseGroupId }).IsUnique().HasFilter("\"ReleaseGroupId\" IS NOT NULL");
            e.HasIndex(x => new { x.AccountId, x.ArtistId }).IsUnique().HasFilter("\"ArtistId\" IS NOT NULL");
            e.HasIndex(x => new { x.AccountId, x.WorkId }).IsUnique().HasFilter("\"WorkId\" IS NOT NULL");
        });

        builder.Entity<Rating>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasOne<Recording>().WithMany().HasForeignKey(x => x.RecordingId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<MediaFile>().WithMany().HasForeignKey(x => x.MediaFileId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<ReleaseGroup>().WithMany().HasForeignKey(x => x.ReleaseGroupId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Artist>().WithMany().HasForeignKey(x => x.ArtistId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Account>().WithMany().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Cascade);
            e.ToTable(table => table.HasCheckConstraint("CK_Ratings_Value", $"\"Value\" BETWEEN {Rating.Lowest} AND {Rating.Highest}"));
            e.HasQueryFilter(x => x.AccountId == AccountId);
            e.HasIndex(x => new { x.AccountId, x.RecordingId }).IsUnique().HasFilter("\"RecordingId\" IS NOT NULL");
            e.HasIndex(x => new { x.AccountId, x.MediaFileId }).IsUnique().HasFilter("\"MediaFileId\" IS NOT NULL");
            e.HasIndex(x => new { x.AccountId, x.ReleaseGroupId }).IsUnique().HasFilter("\"ReleaseGroupId\" IS NOT NULL");
            e.HasIndex(x => new { x.AccountId, x.ArtistId }).IsUnique().HasFilter("\"ArtistId\" IS NOT NULL");
        });

        builder.Entity<Tag>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).HasMaxLength(Tag.NameLength).IsRequired();
            e.HasOne<Account>().WithMany().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Cascade);

            // Cascade: a tag deleted takes every tag below it.
            e.HasOne<Tag>().WithMany().HasForeignKey(x => x.ParentId).OnDelete(DeleteBehavior.Cascade);
            e.HasQueryFilter(x => x.AccountId == AccountId);
            e.HasIndex(x => new { x.AccountId, x.ParentId, x.Name }).IsUnique().AreNullsDistinct(false);
        });

        builder.Entity<SongTag>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasOne(x => x.Tag).WithMany().HasForeignKey(x => x.TagId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Recording>().WithMany().HasForeignKey(x => x.RecordingId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<MediaFile>().WithMany().HasForeignKey(x => x.MediaFileId).OnDelete(DeleteBehavior.Cascade);

            // The tag's own filter, through it, so a required navigation never
            // reaches a tag the context cannot see.
            e.HasQueryFilter(x => x.Tag!.AccountId == AccountId);
            e.HasIndex(x => new { x.TagId, x.RecordingId }).IsUnique().HasFilter("\"RecordingId\" IS NOT NULL");
            e.HasIndex(x => new { x.TagId, x.MediaFileId }).IsUnique().HasFilter("\"MediaFileId\" IS NOT NULL");
        });

        builder.Entity<PlaylistFolder>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).HasMaxLength(PlaylistFolder.NameLength).IsRequired();
            e.HasOne<Account>().WithMany().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<PlaylistFolder>().WithMany().HasForeignKey(x => x.ParentId).OnDelete(DeleteBehavior.Cascade);
            e.HasQueryFilter(x => x.AccountId == AccountId);
        });

        builder.Entity<PlaylistPlacement>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Playlist).HasMaxLength(1000).IsRequired();
            e.HasOne<Account>().WithMany().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Cascade);

            // Cascade: a folder goes only when empty, so what it takes is a
            // placement whose playlist is gone.
            e.HasOne<PlaylistFolder>().WithMany().HasForeignKey(x => x.FolderId).OnDelete(DeleteBehavior.Cascade);
            e.HasQueryFilter(x => x.AccountId == AccountId);
            e.HasIndex(x => new { x.AccountId, x.Playlist }).IsUnique();
            e.HasIndex(x => x.Playlist);
        });

        builder.Entity<PlayQueue>(e =>
        {
            e.HasKey(x => x.AccountId);
            e.HasOne<Account>().WithMany().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Cascade);
            e.HasQueryFilter(x => x.AccountId == AccountId);
        });

        builder.Entity<Play>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasOne<Account>().WithMany().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.MediaFile).WithMany().HasForeignKey(x => x.MediaFileId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne<Recording>().WithMany().HasForeignKey(x => x.RecordingId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne<ReleaseGroup>().WithMany().HasForeignKey(x => x.ReleaseGroupId).OnDelete(DeleteBehavior.SetNull);
            e.HasQueryFilter(x => x.AccountId == AccountId);
            e.HasIndex(x => new { x.AccountId, x.PlayedUtc }).IsUnique();
            e.HasIndex(x => x.AccountId).HasFilter("\"ForwardedUtc\" IS NULL").HasDatabaseName("IX_Plays_AccountId_Unforwarded");
        });

        builder.Entity<DownloadJob>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Provider).HasMaxLength(64).IsRequired();
            e.Property(x => x.AlbumId).HasMaxLength(200).IsRequired();
            e.Property(x => x.Title).HasMaxLength(500).IsRequired();
            e.Property(x => x.Artist).HasMaxLength(500);
            e.Property(x => x.TrackId).HasMaxLength(200);
            e.Property(x => x.HeldFolder).HasMaxLength(4096);
            e.Property(x => x.ActorId).HasMaxLength(200).IsRequired();
            e.Property(x => x.ProviderDownloadId).HasMaxLength(200);
            e.Property(x => x.Message).HasMaxLength(2000);
            e.Property(x => x.ResultJson).HasColumnType("jsonb");
            e.Property(x => x.Kind).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.State).HasConversion<string>().HasMaxLength(16);

            // The worker's whole query: what is still going.
            e.HasIndex(x => x.State).HasFilter("\"State\" IN ('Queued', 'Preparing', 'Importing')")
                .HasDatabaseName("IX_DownloadJobs_State_Active");
            e.HasIndex(x => new { x.Provider, x.AlbumId });
        });

        builder.Entity<ArtistCredit>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.JoinPhrase).HasMaxLength(100);
            e.Property(x => x.CreditedAs).HasMaxLength(1000);
            e.HasOne(x => x.Artist)
                .WithMany(a => a.Credits)
                .HasForeignKey(x => x.ArtistId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.RecordingId);
            e.HasIndex(x => x.ReleaseId);
            e.HasIndex(x => x.ReleaseGroupId);
        });

        builder.Entity<Relationship>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.SourceType).HasMaxLength(50).IsRequired();
            e.Property(x => x.TargetType).HasMaxLength(50).IsRequired();
            e.Property(x => x.Type).HasMaxLength(100).IsRequired();
            e.Property(x => x.Attribute).HasMaxLength(200);

            // "everything this engineer touched" walks this index.
            e.HasIndex(x => new { x.TargetType, x.TargetId, x.Type });
            e.HasIndex(x => new { x.SourceType, x.SourceId, x.Type });

            // The typed end of the same links, which is what a browse query can
            // actually join on. Cascade: a relationship describes a link between
            // two entities and means nothing once either is gone.
            e.HasOne<Artist>()
                .WithMany(a => a.Relationships)
                .HasForeignKey(x => x.ArtistId)
                .OnDelete(DeleteBehavior.Cascade);

            e.HasIndex(x => x.ArtistId);
        });

        builder.Entity<Contribution>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Type).HasMaxLength(100).IsRequired();
            e.Property(x => x.Attributes).HasMaxLength(500);
            e.Property(x => x.Name).HasMaxLength(1000).IsRequired();
            e.Property(x => x.Source).HasMaxLength(50);

            // Cascade from both ends: a contribution is a statement about one
            // recording or one work and means nothing once it is gone — and a
            // bulk delete of recordings relies on the database to follow it.
            e.HasOne<Recording>()
                .WithMany(r => r.Contributions)
                .HasForeignKey(x => x.RecordingId)
                .OnDelete(DeleteBehavior.Cascade);

            e.HasOne<Work>()
                .WithMany(w => w.Contributions)
                .HasForeignKey(x => x.WorkId)
                .OnDelete(DeleteBehavior.Cascade);

            e.HasIndex(x => x.RecordingId);
            e.HasIndex(x => x.WorkId);
        });

        builder.Entity<RecordingSession>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Type).HasMaxLength(100).IsRequired();
            e.Property(x => x.Name).HasMaxLength(1000).IsRequired();

            // Contribution's reason: a statement about one recording.
            e.HasOne<Recording>()
                .WithMany(r => r.Sessions)
                .HasForeignKey(x => x.RecordingId)
                .OnDelete(DeleteBehavior.Cascade);

            e.HasIndex(x => x.RecordingId);
        });

        builder.Entity<DomainEvent>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Type).HasMaxLength(200).IsRequired();
            e.Property(x => x.SubjectType).HasMaxLength(50).IsRequired();
            e.Property(x => x.SubjectId).HasMaxLength(200).IsRequired();
            e.Property(x => x.ActorId).HasMaxLength(200).IsRequired();
            e.Property(x => x.CorrelationId).HasMaxLength(200);

            // JSONB, so a new event type never needs a migration and the payload
            // stays queryable.
            e.Property(x => x.PayloadJson).HasColumnType("jsonb").IsRequired();

            // Reading one subject's history — how the undo journal works.
            e.HasIndex(x => new { x.SubjectType, x.SubjectId, x.OccurredAtUtc });

            // Reversing a whole batch as a unit.
            e.HasIndex(x => x.CorrelationId).HasFilter("\"CorrelationId\" IS NOT NULL");
            e.HasIndex(x => x.OccurredAtUtc);
        });

        builder.Entity<ReleaseCandidateSet>(e =>
        {
            // The component's own stamp is the key. No surrogate: there is
            // exactly one candidate set per component, the component has no row
            // of its own anywhere, and a generated id would only add a second
            // way to name the same thing.
            e.HasKey(x => x.ComponentUtc);

            e.Property(x => x.DocumentJson).HasColumnType("jsonb").IsRequired();

            // No foreign key to MediaFiles, deliberately. The component is not a
            // row, and the files that make it up leave it — a scan clears their
            // stamp, a person answers half of it — so there is nothing stable to
            // point at. `Files` is what catches that instead; see the entity.
            e.HasIndex(x => x.GatheredUtc);
        });

        builder.Entity<DiscoveredRecord>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Source).HasMaxLength(64).IsRequired();
            e.Property(x => x.SourceId).HasMaxLength(128).IsRequired();
            e.Property(x => x.Title).HasMaxLength(1000).IsRequired();
            e.Property(x => x.Barcode).HasMaxLength(64);
            e.Property(x => x.CoverUrl).HasMaxLength(2000);

            e.HasOne(x => x.Artist)
                .WithMany()
                .HasForeignKey(x => x.ArtistId)
                .OnDelete(DeleteBehavior.Cascade);

            // The natural key, and the reason this table can be written twice
            // without growing: a source's own id for a record survives the shop
            // retitling it, where a title does not. Scoped by artist as well
            // because the same compilation is listed under everyone on it, and
            // the shelf it appears on is one artist's.
            e.HasIndex(x => new { x.ArtistId, x.Source, x.SourceId }).IsUnique();
        });

        builder.Entity<ReleaseCover>(e =>
        {
            e.HasKey(x => x.ReleaseId);
            e.Property(x => x.MediaType).HasMaxLength(100);
            e.Property(x => x.QobuzAlbumId).HasMaxLength(64);
            e.HasOne<Release>()
                .WithOne()
                .HasForeignKey<ReleaseCover>(x => x.ReleaseId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<AlbumMotion>(e =>
        {
            e.HasKey(x => x.ReleaseGroupId);
            e.Property(x => x.AppleAlbumId).HasMaxLength(32);
            e.Property(x => x.Storefront).HasMaxLength(8);
            e.Property(x => x.MatchedBy).HasMaxLength(40);
            e.HasOne<ReleaseGroup>()
                .WithOne()
                .HasForeignKey<AlbumMotion>(x => x.ReleaseGroupId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<GenreDescription>(e =>
        {
            e.HasKey(x => x.Genre);
            e.Property(x => x.Genre).HasMaxLength(100);
            e.Property(x => x.Title).HasMaxLength(200);
            e.Property(x => x.Url).HasMaxLength(1000);
        });

        builder.Entity<RecordingLyrics>(e =>
        {
            e.HasKey(x => x.RecordingId);
            e.Property(x => x.MatchedBy).HasMaxLength(40);
            e.HasOne<Recording>()
                .WithOne(x => x.Lyrics)
                .HasForeignKey<RecordingLyrics>(x => x.RecordingId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<AlbumBooklet>(e =>
        {
            e.HasKey(x => x.ReleaseGroupId);
            e.Property(x => x.QobuzAlbumId).HasMaxLength(32);
            e.HasOne<ReleaseGroup>()
                .WithOne()
                .HasForeignKey<AlbumBooklet>(x => x.ReleaseGroupId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Files)
                .WithOne()
                .HasForeignKey(x => x.ReleaseGroupId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<AlbumBookletFile>(e =>
        {
            e.HasKey(x => new { x.ReleaseGroupId, x.Position });
            e.Property(x => x.Source).HasMaxLength(16);
            e.Property(x => x.SourceId).HasMaxLength(32);
            e.Property(x => x.MediaType).HasMaxLength(100);
        });

        builder.Entity<ArtistImage>(e =>
        {
            // Keyed on the pair, so one artist can have a portrait and a banner.
            // The default is what the rows written before the banner existed
            // are: every one of them is a portrait.
            e.HasKey(x => new { x.ArtistId, x.Kind });
            e.Property(x => x.Kind).HasMaxLength(20).HasDefaultValue("portrait");
            e.Property(x => x.MediaType).HasMaxLength(100);
            e.HasOne<Artist>()
                .WithMany()
                .HasForeignKey(x => x.ArtistId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<SmartPlaylist>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).HasMaxLength(SmartPlaylist.NameLength).IsRequired();
            e.Property(x => x.Path).HasMaxLength(1000).IsRequired();
            e.HasIndex(x => x.Path).IsUnique();
            e.Property(x => x.CriteriaJson).HasColumnType("jsonb").IsRequired();
            e.HasOne<Account>().WithMany().HasForeignKey(x => x.OwnerId).OnDelete(DeleteBehavior.SetNull);
        });

        base.OnModelCreating(builder);

        // After the base call, which is where Identity configures its own.
        builder.Entity<Account>(e =>
        {
            e.Property(x => x.SubsonicPassword).HasMaxLength(2000);
            e.Property(x => x.ListenBrainzToken).HasMaxLength(2000);
            e.Property(x => x.ListenBrainzUser).HasMaxLength(200);
        });

        builder.Entity<ApiKey>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).HasMaxLength(ApiKey.NameLength).IsRequired();
            e.Property(x => x.Hash).HasMaxLength(32).IsRequired();
            e.HasIndex(x => x.Hash).IsUnique();
            e.HasIndex(x => x.AccountId);
            e.HasOne<Account>().WithMany().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Cascade);
        });
    }
}
