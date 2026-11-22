using Fonoteca.Api.Library;
using Fonoteca.Api.Matching;
using Fonoteca.Api.Realtime;
using Fonoteca.Data;
using Fonoteca.Domain.Abstractions;
using Fonoteca.Domain.Catalogue;
using Fonoteca.Domain.Identification;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Fonoteca.Providers.Qobuz;
using Fonoteca.Providers.Wikidata;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Npgsql;

namespace Fonoteca.Integration.Tests;

/// <summary>
/// The enrichment pass, against real PostgreSQL and stubbed providers.
/// </summary>
/// <remarks>
/// No files and no audio, which is the point rather than a shortcut: this pass
/// reads fingerprints out of the catalogue and never opens anything, so a test
/// that needed a library on disk would be testing something the pass does not
/// do. Both web services are stubbed; everything else — the service graph, the
/// upserts, the migration — is the one the application runs.
/// </remarks>
[Collection(nameof(PostgresCollection))]
public sealed partial class EnrichmentPassTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static readonly Mbid Recording = Mb("85db2cdf-80c9-4aa2-9789-19328dde47ed");
    private static readonly Mbid SecondRecording = Mb("e52e52b6-ee59-4be4-a858-88d3dd4742b4");
    private static readonly Mbid WorkId = Mb("70729fa3-654b-4a0b-85ec-5c0ba3b3fb80");
    private static readonly Mbid Mozart = Mb("b972f589-fb0e-474e-b64a-803b0364fa75");
    private static readonly Mbid Karajan = Mb("5b11f4ce-a62d-471e-81fc-a69a8278c7da");
    private static readonly Mbid Berliner = Mb("d0e5b1e2-9d3b-4d6b-9a0b-7c8f9a0b1c2d");
    private static readonly Mbid Unheld = Mb("f1e2d3c4-b5a6-4978-8695-a4b3c2d1e0f9");
    private static readonly Mbid Soloist = Mb("c1d2e3f4-a5b6-4c7d-8e9f-0a1b2c3d4e5f");

    private readonly List<ServiceProvider> _providers = [];

    private string _connectionString = string.Empty;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _connectionString = await postgres.CreateDatabaseAsync(Token);

        await using var db = PostgresFixture.CreateContext(_connectionString);
        await db.Database.MigrateAsync(Token);
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var provider in _providers) await provider.DisposeAsync();

        // A database per test is a connection pool per test, idle until
        // pruned: released here, or a class this size runs PostgreSQL out of
        // connections before its last tests start.
        using var connection = new NpgsqlConnection(_connectionString);
        NpgsqlConnection.ClearPool(connection);
    }

    /// <summary>
    /// The case the feature exists for. One file, four artists, and only one of
    /// them on the credit line.
    /// </summary>
    [Fact]
    public async Task AClassicalTrackIsFiledUnderItsComposerConductorAndOrchestra()
    {
        await SeedAsync(("Karajan/Beethoven 5/01 - Allegro.flac", Cluster(1)));

        var services = Build(Answering(Recording), Classical());
        await EnrichAsync(services);

        await using var db = PostgresFixture.CreateContext(_connectionString);

        var artists = await db.Artists.AsNoTracking().OrderBy(a => a.Name).ToListAsync(Token);

        Assert.Equal(
            ["Berliner Philharmoniker", "Herbert von Karajan", "Wolfgang Amadeus Mozart"],
            artists.Select(a => a.Name));

        // The soloist is fetched and deliberately not credited — see
        // PrimaryCredits. Forty of these on one recording is what the rule is
        // protecting the artist list from.
        Assert.DoesNotContain(artists, a => a.Mbid == Soloist);

        var file = await db.MediaFiles.AsNoTracking().SingleAsync(Token);

        Assert.NotNull(file.RecordingId);
        Assert.Equal(EnrichmentOutcome.Linked, file.EnrichmentOutcome);
        Assert.NotNull(file.RecordingLookupUtc);

        var recording = await db.Recordings.AsNoTracking().SingleAsync(Token);
        Assert.Equal(Recording, recording.Mbid);
        Assert.NotNull(recording.WorkId);

        // The credit line, which for a classical recording names the composer
        // and nobody who played it.
        var credit = await db.ArtistCredits.AsNoTracking().SingleAsync(Token);
        var composer = artists.Single(a => a.Mbid == Mozart);
        Assert.Equal(composer.Id, credit.ArtistId);

        // The performers, as typed links. The composer arrives twice — billed and
        // as the work's writer — and PrimaryCredits keeps the stronger claim, so
        // there is no composer relationship beside the credit above.
        var links = await db.Relationships.AsNoTracking().OrderBy(r => r.Type).ToListAsync(Token);

        Assert.Equal(["conductor", "ensemble"], links.Select(r => r.Type));
        Assert.All(links, link => Assert.Equal("artist", link.SourceType));
        Assert.All(links, link => Assert.Equal("recording", link.TargetType));
    }

    /// <summary>
    /// A composer whose work MusicBrainz links but who is not on the credit line
    /// lands as a work relationship, which is what makes "everything this
    /// composer wrote" answerable across every performance of it.
    /// </summary>
    [Fact]
    public async Task AWritersLinkHangsOffTheWorkRatherThanThePerformance()
    {
        await SeedAsync(("Karajan/Beethoven 5/01 - Allegro.flac", Cluster(1)));

        var services = Build(
            Answering(Recording),
            new StubCatalogue(
                recording: RecordingWith(
                    credits: [Credit(Karajan, "Herbert von Karajan")],
                    relations: []),
                work: WorkWith([Relation("composer", Mozart, "Wolfgang Amadeus Mozart", "Person")])));

        await EnrichAsync(services);

        await using var db = PostgresFixture.CreateContext(_connectionString);

        var work = await db.Works.AsNoTracking().SingleAsync(Token);
        var link = await db.Relationships.AsNoTracking().SingleAsync(Token);

        Assert.Equal("composer", link.Type);
        Assert.Equal("work", link.TargetType);
        Assert.Equal(work.Id.Value, link.TargetId);
        Assert.Equal(work.Id, link.WorkId);
    }

    /// <summary>
    /// Five encodings of one track are one AcoustID cluster, one recording and
    /// one turn at each rate limit — which on a duplicate-heavy library is the
    /// difference between an hour and an afternoon.
    /// </summary>
    [Fact]
    public async Task FilesSharingAClusterCostOneLookupBetweenThem()
    {
        await SeedAsync(
            ("Hart/Seesaw/01 - Nutbush.flac", Cluster(1)),
            ("Hart/Seesaw/01 - Nutbush.mp3", Cluster(1)),
            ("Compilations/Blues/07 - Nutbush.flac", Cluster(1)));

        var lookup = Answering(Recording);
        var catalogue = Collaboration();

        await EnrichAsync(Build(lookup, catalogue));

        Assert.Equal(1, lookup.Calls);
        Assert.Equal(1, catalogue.RecordingCalls);

        await using var db = PostgresFixture.CreateContext(_connectionString);

        // One recording, three files hanging off it. That split is the dedupe
        // anchor the whole entity graph is built around.
        var recording = await db.Recordings.AsNoTracking().SingleAsync(Token);

        Assert.Equal(3, await db.MediaFiles.CountAsync(f => f.RecordingId == recording.Id, Token));
    }

    /// <summary>
    /// A work is shared by every recording of it, so a four-movement symphony
    /// ripped twice is eight recordings and one work lookup.
    /// </summary>
    [Fact]
    public async Task AWorkIsLookedUpOnceHoweverManyRecordingsShareIt()
    {
        await SeedAsync(
            ("Karajan/Beethoven 5/01.flac", Cluster(1)),
            ("Karajan/Beethoven 5/02.flac", Cluster(2)));

        var catalogue = Classical();

        // Two clusters naming two different recordings — two movements of the
        // same symphony — so the recording memo cannot stand in for the work one.
        var lookup = new StubLookup(cluster => cluster == Cluster(1) ? Recording : SecondRecording);

        await EnrichAsync(Build(lookup, catalogue));

        Assert.Equal(2, catalogue.RecordingCalls);
        Assert.Equal(1, catalogue.WorkCalls);

        await using var db = PostgresFixture.CreateContext(_connectionString);

        Assert.Equal(2, await db.Recordings.CountAsync(Token));
        Assert.Equal(1, await db.Works.CountAsync(Token));
    }

    /// <summary>
    /// Both shortfalls are answers rather than errors, and are told apart on the
    /// row — a cluster nobody has linked to MusicBrainz invites submitting one,
    /// a deleted MBID does not.
    /// </summary>
    [Fact]
    public async Task ClustersWithNoRecordingAndRecordingsMusicBrainzLostAreDistinguished()
    {
        await SeedAsync(
            ("Bootlegs/unknown.flac", Cluster(1)),
            ("Karajan/Beethoven 5/01.flac", Cluster(2)));

        // The first cluster resolves to nothing; the second names a recording
        // MusicBrainz answers 404 for.
        var lookup = new StubLookup(cluster => cluster == Cluster(1) ? null : Recording);

        await EnrichAsync(Build(lookup, new StubCatalogue(recording: null, work: null)));

        await using var db = PostgresFixture.CreateContext(_connectionString);

        var rows = await db.MediaFiles.AsNoTracking().OrderBy(f => f.Path).ToListAsync(Token);

        Assert.Equal(EnrichmentOutcome.NoRecording, rows[0].EnrichmentOutcome);
        Assert.Equal(EnrichmentOutcome.RecordingNotFound, rows[1].EnrichmentOutcome);

        // Both were asked and neither will be asked again: the worklist is
        // "have we asked", not "did we get an answer".
        Assert.All(rows, row => Assert.NotNull(row.RecordingLookupUtc));
        Assert.All(rows, row => Assert.Null(row.RecordingId));

        Assert.Equal(0, await PendingAsync(Build(lookup, new StubCatalogue(null, null))));
    }

    /// <summary>
    /// A provider outage must leave the file exactly where it was, or the pass
    /// converts a five-minute network blip into a permanent hole in the library.
    /// </summary>
    [Fact]
    public async Task AnOutageLeavesTheFileOnTheWorklist()
    {
        await SeedAsync(("Karajan/Beethoven 5/01.flac", Cluster(1)));

        var services = Build(Answering(Recording), StubCatalogue.Unavailable());
        await EnrichAsync(services);

        await using var db = PostgresFixture.CreateContext(_connectionString);

        var row = await db.MediaFiles.AsNoTracking().SingleAsync(Token);

        Assert.Null(row.RecordingLookupUtc);
        Assert.Equal(EnrichmentOutcome.NotAttempted, row.EnrichmentOutcome);
        Assert.Equal(1, await PendingAsync(services));
    }

    /// <summary>
    /// A second pass over an unchanged library must be free and must not
    /// duplicate a single row — the upserts key on the MBID for exactly this.
    /// </summary>
    [Fact]
    public async Task ASecondPassIsANoOp()
    {
        await SeedAsync(("Karajan/Beethoven 5/01 - Allegro.flac", Cluster(1)));

        var first = Answering(Recording);
        await EnrichAsync(Build(first, Classical()));

        var second = Answering(Recording);
        var services = Build(second, Classical());

        Assert.Equal(0, await PendingAsync(services));

        await EnrichAsync(services);

        Assert.Equal(0, second.Calls);

        await using var db = PostgresFixture.CreateContext(_connectionString);

        Assert.Equal(1, await db.Recordings.CountAsync(Token));
        Assert.Equal(3, await db.Artists.CountAsync(Token));
        Assert.Equal(1, await db.ArtistCredits.CountAsync(Token));
        Assert.Equal(2, await db.Relationships.CountAsync(Token));
    }

    /// <summary>
    /// A file somebody filed under an album by hand gets its graph, without
    /// spending an AcoustID turn to find out what it already knows.
    /// </summary>
    /// <remarks>
    /// The gap this closes, measured on the target library: 615 files sat at
    /// <see cref="EnrichmentOutcome.LinkedByPerson"/> and 433 of them had no
    /// work at all — Beethoven's complete symphonies among them, 33 movements
    /// whose album page therefore had nothing to group by. They are unreachable
    /// by the first worklist on all three of its clauses: AcoustID never placed
    /// them, so most carry no cluster; the album screen stamps
    /// <c>RecordingLookupUtc</c>; and the decision stamps
    /// <c>IdentityDecidedUtc</c>.
    /// </remarks>
    [Fact]
    public async Task AFilePersonFiledUnderAnAlbumIsEnrichedFromTheRecordingItAlreadyHas()
    {
        await SeedPersonFiledAsync("Concertgebouw/Beethoven 1/01 - Adagio molto.flac");

        var lookup = Answering(Recording);
        var catalogue = Classical();
        var services = Build(lookup, catalogue);

        // It is on the worklist, so the dashboard's count is honest about it.
        Assert.Equal(1, await PendingAsync(services));

        await EnrichAsync(services);

        // The recording MBID was already in the catalogue, so no AcoustID turn
        // was spent working out what this file is.
        Assert.Equal(0, lookup.Calls);
        Assert.Equal(1, catalogue.RecordingCalls);

        await using var db = PostgresFixture.CreateContext(_connectionString);

        var file = await db.MediaFiles.AsNoTracking().SingleAsync(Token);

        // Now it is what the value promises: linked, with its artists.
        Assert.Equal(EnrichmentOutcome.Linked, file.EnrichmentOutcome);

        var recording = await db.Recordings
            .AsNoTracking()
            .Include(r => r.Work)
            .SingleAsync(Token);

        Assert.Equal("Symphony no. 40 in G minor, K. 550", recording.Work?.Title);

        // The conductor and the orchestra, which a release track list never had.
        // The soloist is absent on purpose: PrimaryCredits excludes individual
        // instrument performers, and this pass is the same rule as the other.
        Assert.Equal(
            ["Berliner Philharmoniker", "Herbert von Karajan", "Wolfgang Amadeus Mozart"],
            await db.Artists.AsNoTracking().OrderBy(a => a.Name).Select(a => a.Name)
                .ToListAsync(Token));

        // And it is off the worklist, so a second pass spends nothing.
        Assert.Equal(0, await PendingAsync(services));
    }

    /// <summary>
    /// A recording MusicBrainz will not produce leaves the person's decision
    /// exactly where it was.
    /// </summary>
    /// <remarks>
    /// <c>RecordingNotFound</c> is one of the two outcomes the by-hand album
    /// screen reads as an open question, so writing it here would put somebody's
    /// answered file back on the worklist as a question — undoing the decision
    /// this pass exists to complete.
    /// </remarks>
    [Fact]
    public async Task ARecordingMusicBrainzCannotProduceLeavesTheDecisionAlone()
    {
        await SeedPersonFiledAsync("Concertgebouw/Beethoven 1/01 - Adagio molto.flac");

        await EnrichAsync(Build(Answering(Recording), new StubCatalogue(recording: null, work: null)));

        await using var db = PostgresFixture.CreateContext(_connectionString);

        var file = await db.MediaFiles.AsNoTracking().SingleAsync(Token);

        Assert.Equal(EnrichmentOutcome.LinkedByPerson, file.EnrichmentOutcome);
        Assert.NotNull(file.RecordingId);
    }

    /// <summary>
    /// A download filed under a MusicBrainz recording (ADR 0011) is given its
    /// graph the same way, and stays the shop's answer, asked once.
    /// </summary>
    [Fact]
    public async Task ADownloadFiledUnderAMusicBrainzRecordingIsEnrichedAndStaysTheShops()
    {
        await SeedPersonFiledAsync("Concertgebouw/Beethoven 1/01 - Adagio molto.flac", byShop: true);

        var services = Build(Answering(Recording), Classical());
        Assert.Equal(1, await PendingAsync(services));

        await EnrichAsync(services);

        await using var db = PostgresFixture.CreateContext(_connectionString);
        var file = await db.MediaFiles.AsNoTracking().SingleAsync(Token);

        Assert.Equal(EnrichmentOutcome.LinkedByProvider, file.EnrichmentOutcome);
        Assert.NotNull(file.RecordingLookupUtc);
        Assert.Contains("Herbert von Karajan", await db.Artists.AsNoTracking().Select(a => a.Name).ToListAsync(Token));
        Assert.Equal(0, await PendingAsync(services));
    }

    [Fact]
    public async Task ADownloadsRecordingMusicBrainzCannotProduceIsAskedOnce()
    {
        await SeedPersonFiledAsync("Concertgebouw/Beethoven 1/01 - Adagio molto.flac", byShop: true);

        var services = Build(Answering(Recording), new StubCatalogue(recording: null, work: null));
        await EnrichAsync(services);

        await using var db = PostgresFixture.CreateContext(_connectionString);
        var file = await db.MediaFiles.AsNoTracking().SingleAsync(Token);

        Assert.Equal(EnrichmentOutcome.LinkedByProvider, file.EnrichmentOutcome);
        Assert.NotNull(file.RecordingLookupUtc);
        Assert.Equal(0, await PendingAsync(services));
    }

    /// <summary>
    /// A recording MusicBrainz merged into another moves everything it held onto
    /// the survivor, and nobody's answer changes hands.
    /// </summary>
    /// <remarks>
    /// The shape of the three files found on 2026-09-28: the survivor already has
    /// a row, because a stored edition printed it, so the old row cannot take
    /// the new MBID and must be folded in. The seated file is the one that loses
    /// most if this is done carelessly — <c>Tracks.RecordingId</c> cascades and
    /// <c>MediaFiles.TrackId</c> sets null, so a track deleted and re-added
    /// strips the file's position without a word.
    /// </remarks>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AMergedRecordingMovesEveryFileAndTrackToTheSurvivor(bool survivorLoved)
    {
        await SeedPersonFiledAsync("Concertgebouw/Beethoven 1/01 - Adagio molto.flac");

        var survivorMbid = Mb("18ca3bc6-b646-4a6b-82bc-07584bd28e95");
        MediaFileId seated, ruleOwned, albumByHand;
        TrackId track;
        RecordingId survivorRow;
        DateTimeOffset decided = new(2026, 9, 1, 0, 0, 0, TimeSpan.Zero);
        var other = Guid.CreateVersion7();

        await using (var seed = PostgresFixture.CreateContext(_connectionString))
        {
            var old = await seed.Recordings.SingleAsync(Token);

            var survivor = new Recording { Id = RecordingId.New(), Title = "Survivor", Mbid = survivorMbid };
            survivorRow = survivor.Id;
            seed.Recordings.Add(survivor);

            // A heart on the old row moves to the survivor, unless the survivor
            // has one from the same account: another account's always moves.
            seed.Users.Add(new Account { Id = other, UserName = "other", NormalizedUserName = "OTHER", CreatedUtc = decided });
            seed.Loves.Add(new Love { Id = Guid.CreateVersion7(), RecordingId = old.Id, LovedUtc = decided });
            seed.Loves.Add(new Love { Id = Guid.CreateVersion7(), RecordingId = old.Id, AccountId = other, LovedUtc = decided });
            if (survivorLoved)
            {
                seed.Loves.Add(new Love { Id = Guid.CreateVersion7(), RecordingId = survivor.Id, LovedUtc = decided.AddDays(1) });
            }

            // So does a rating, once per account.
            seed.Ratings.Add(new Rating { Id = Guid.CreateVersion7(), RecordingId = old.Id, AccountId = other, Value = 3, RatedUtc = decided });
            if (survivorLoved)
            {
                seed.Ratings.Add(new Rating { Id = Guid.CreateVersion7(), RecordingId = survivor.Id, AccountId = other, Value = 5, RatedUtc = decided });
            }

            // A listener's tag moves the same way, once per tag.
            var tag = new Tag { Id = Guid.CreateVersion7(), AccountId = other, Name = "Mine" };
            seed.Tags.Add(tag);
            seed.SongTags.Add(new SongTag { Id = Guid.CreateVersion7(), TagId = tag.Id, RecordingId = old.Id });
            if (survivorLoved) seed.SongTags.Add(new SongTag { Id = Guid.CreateVersion7(), TagId = tag.Id, RecordingId = survivor.Id });

            // A play whose file is gone counts on the recording it held, so it moves too.
            seed.Plays.Add(new Play { Id = Guid.CreateVersion7(), AccountId = other, PlayedUtc = decided, RecordingId = old.Id });

            var release = new Release { Id = ReleaseId.New(), Title = "Symphonies", Mbid = Mb("a0000000-0000-4000-8000-000000000001") };
            seed.Releases.Add(release);

            track = TrackId.New();
            seed.Tracks.Add(new Track { Id = track, ReleaseId = release.Id, RecordingId = old.Id, Position = 1 });

            var artist = new Artist { Id = ArtistId.New(), Name = "Old credit", Mbid = Mb("a0000000-0000-4000-8000-000000000002") };
            seed.Artists.Add(artist);
            seed.ArtistCredits.Add(new ArtistCredit { Id = Guid.CreateVersion7(), ArtistId = artist.Id, RecordingId = old.Id, Position = 0 });

            // A typed link on the old row too, which holds it in place: the
            // foreign key is NO ACTION, so a row still linked cannot be removed.
            seed.Relationships.Add(new Relationship
            {
                Id = Guid.CreateVersion7(),
                SourceType = RelationshipTargets.Artist,
                SourceId = artist.Id.Value,
                TargetType = RelationshipTargets.Recording,
                TargetId = old.Id.Value,
                Type = "conductor",
                ArtistId = artist.Id,
                RecordingId = old.Id,
            });

            seated = MediaFileId.New();
            seed.MediaFiles.Add(new MediaFile
            {
                Id = seated,
                Path = "Concertgebouw/Beethoven 1/02 - Allegro.flac",
                SizeBytes = 1024,
                LastModifiedUtc = DateTimeOffset.UtcNow,
                RecordingId = old.Id,
                RecordingLookupUtc = decided,
                EnrichmentOutcome = EnrichmentOutcome.Linked,
                AttributionOutcome = ReleaseAttributionOutcome.AttributedByPerson,
                ReleaseId = release.Id,
                TrackId = track,
                ReleaseLookupUtc = decided,
                ReleaseDecidedUtc = decided,
            });

            ruleOwned = MediaFileId.New();
            seed.MediaFiles.Add(new MediaFile
            {
                Id = ruleOwned,
                Path = "Concertgebouw/Beethoven 1/03 - Menuetto.flac",
                SizeBytes = 1024,
                LastModifiedUtc = DateTimeOffset.UtcNow,
                RecordingId = old.Id,
                RecordingLookupUtc = decided,
                EnrichmentOutcome = EnrichmentOutcome.Linked,
                AttributionOutcome = ReleaseAttributionOutcome.GroupOnly,
                ReleaseLookupUtc = decided,
            });

            albumByHand = MediaFileId.New();
            seed.MediaFiles.Add(new MediaFile
            {
                Id = albumByHand,
                Path = "Concertgebouw/Beethoven 1/04 - Finale.flac",
                SizeBytes = 1024,
                LastModifiedUtc = DateTimeOffset.UtcNow,
                RecordingId = old.Id,
                RecordingLookupUtc = decided,
                EnrichmentOutcome = EnrichmentOutcome.Linked,
                AttributionOutcome = ReleaseAttributionOutcome.AlbumByPerson,
                ReleaseLookupUtc = decided,
                ReleaseDecidedUtc = decided,
            });

            await seed.SaveChangesAsync(Token);
        }

        var catalogue = Classical(merged: new Dictionary<Mbid, Mbid> { [Recording] = survivorMbid });

        await EnrichAsync(Build(Answering(Recording), catalogue));

        await using var db = PostgresFixture.CreateContext(_connectionString);

        // One row, the one that was already there.
        var recording = await db.Recordings.AsNoTracking().SingleAsync(Token);
        Assert.Equal(survivorRow, recording.Id);
        Assert.Equal(survivorMbid, recording.Mbid);

        var files = await db.MediaFiles.AsNoTracking().ToListAsync(Token);
        Assert.All(files, file => Assert.Equal(survivorRow, file.RecordingId));

        // The track moved in place, so the seated file still sits on it.
        var moved = await db.Tracks.AsNoTracking().SingleAsync(Token);
        Assert.Equal(track, moved.Id);
        Assert.Equal(survivorRow, moved.RecordingId);

        var person = files.Single(file => file.Id == seated);
        Assert.Equal(track, person.TrackId);
        Assert.Equal(ReleaseAttributionOutcome.AttributedByPerson, person.AttributionOutcome);
        Assert.Equal(decided, person.ReleaseDecidedUtc);
        Assert.Equal(decided, person.ReleaseLookupUtc);

        // The rule's file goes back through attribution, and so does one whose
        // album alone a person named — its pressing is still the rule's to prove.
        // The file a person seated does not: its track moved with it.
        Assert.Null(files.Single(file => file.Id == ruleOwned).ReleaseLookupUtc);

        var album = files.Single(file => file.Id == albumByHand);
        Assert.Null(album.ReleaseLookupUtc);
        Assert.Equal(ReleaseAttributionOutcome.AlbumByPerson, album.AttributionOutcome);
        Assert.Equal(decided, album.ReleaseDecidedUtc);

        // The person-filed file is still the person's.
        var filed = files.Single(file => file.Id != seated && file.Id != ruleOwned && file.Id != albumByHand);
        Assert.NotNull(filed.IdentityDecidedUtc);
        Assert.NotNull(filed.AcoustIdDecidedUtc);

        Assert.False(await db.ArtistCredits.AnyAsync(c => c.Artist!.Name == "Old credit", Token));
        Assert.False(await db.Relationships.AnyAsync(r => r.ArtistId == db.Artists.Single(a => a.Name == "Old credit").Id, Token));

        var merge = await db.DomainEvents.AsNoTracking().SingleAsync(e => e.Type == "catalogue.recording.merged", Token);
        Assert.Equal(Recording.Value.ToString(), merge.SubjectId);
        Assert.Equal("system", merge.ActorId);

        var loves = await db.Loves.IgnoreQueryFilters().AsNoTracking().ToListAsync(Token);
        Assert.All(loves, love => Assert.Equal(survivorRow, love.RecordingId));
        Assert.Equal(survivorLoved ? decided.AddDays(1) : decided, loves.Single(love => love.AccountId == null).LovedUtc);
        Assert.Equal(decided, loves.Single(love => love.AccountId == other).LovedUtc);
        var rating = Assert.Single(await db.Ratings.IgnoreQueryFilters().AsNoTracking().ToListAsync(Token));
        Assert.Equal(survivorRow, rating.RecordingId);
        Assert.Equal(survivorLoved ? 5 : 3, rating.Value);
        Assert.Equal(survivorRow, Assert.Single(await db.SongTags.IgnoreQueryFilters().AsNoTracking().ToListAsync(Token)).RecordingId);
        Assert.Equal(survivorRow, Assert.Single(await db.Plays.IgnoreQueryFilters().AsNoTracking().ToListAsync(Token)).RecordingId);
    }

    /// <summary>
    /// AcoustID still naming an MBID MusicBrainz has merged is the commonest way
    /// a merge arrives, and it folds the old row in the same way.
    /// </summary>
    /// <remarks>
    /// AcoustID's links trail MusicBrainz's merges, so the cluster names the old
    /// id and the lookup answers with the survivor. The file already linked to
    /// the old row is the one this would strand.
    /// </remarks>
    [Fact]
    public async Task AMergeAcoustIdStillNamesIsFoldedIntoTheSurvivor()
    {
        await SeedAsync(("Karajan/Beethoven 5/01 - Allegro.flac", Cluster(1)));

        var survivorMbid = Mb("d91d6ea4-a1a6-4945-b372-6b4fae18f6b6");
        var earlier = MediaFileId.New();

        await using (var seed = PostgresFixture.CreateContext(_connectionString))
        {
            var old = new Recording { Id = RecordingId.New(), Title = "Old", Mbid = Recording };
            seed.Recordings.Add(old);

            seed.MediaFiles.Add(new MediaFile
            {
                Id = earlier,
                Path = "Karajan/Beethoven 5/02 - Andante.flac",
                SizeBytes = 1024,
                LastModifiedUtc = DateTimeOffset.UtcNow,
                RecordingId = old.Id,
                RecordingLookupUtc = DateTimeOffset.UtcNow,
                EnrichmentOutcome = EnrichmentOutcome.Linked,
                ReleaseLookupUtc = DateTimeOffset.UtcNow,
            });

            await seed.SaveChangesAsync(Token);
        }

        await EnrichAsync(Build(
            Answering(Recording),
            Classical(merged: new Dictionary<Mbid, Mbid> { [Recording] = survivorMbid })));

        await using var db = PostgresFixture.CreateContext(_connectionString);

        var recording = await db.Recordings.AsNoTracking().SingleAsync(Token);
        Assert.Equal(survivorMbid, recording.Mbid);

        var files = await db.MediaFiles.AsNoTracking().ToListAsync(Token);
        Assert.All(files, file => Assert.Equal(recording.Id, file.RecordingId));
        Assert.Null(files.Single(file => file.Id == earlier).ReleaseLookupUtc);

        Assert.Equal(
            1,
            await db.DomainEvents.CountAsync(e => e.Type == "catalogue.recording.merged", Token));
    }

    /// <summary>
    /// An artist MusicBrainz merged is said out loud rather than renamed in silence.
    /// </summary>
    /// <remarks>
    /// The row keeps the old MBID — moving artists is not built — so the journal
    /// entry is the only durable trace that the facts written onto it are the
    /// survivor's.
    /// </remarks>
    [Fact]
    public async Task AMergedArtistIsJournalled()
    {
        await SeedArtistAsync(Karajan, "Karajan");

        var survivor = Mb("e0000000-0000-4000-8000-000000000003");

        await EnrichAsync(Build(
            Answering(Recording),
            new StubCatalogue(
                recording: null,
                work: null,
                artist: Conductor(),
                merged: new Dictionary<Mbid, Mbid> { [Karajan] = survivor })));

        await using var db = PostgresFixture.CreateContext(_connectionString);

        var merge = await db.DomainEvents.AsNoTracking().SingleAsync(e => e.Type == "catalogue.artist.merged", Token);
        Assert.Equal(Karajan.Value.ToString(), merge.SubjectId);
        Assert.Equal("system", merge.ActorId);
        Assert.Contains(survivor.Value.ToString(), merge.PayloadJson, StringComparison.Ordinal);

        Assert.Equal(Karajan, (await db.Artists.AsNoTracking().SingleAsync(Token)).Mbid);
    }

    /// <summary>
    /// A file as the by-hand album screen leaves it: an identity off a release
    /// track list, a lookup stamp, a decision stamp, and no cluster.
    /// </summary>
    private async Task SeedPersonFiledAsync(string path, bool byShop = false)
    {
        await using var db = PostgresFixture.CreateContext(_connectionString);

        var recording = new Recording
        {
            Id = RecordingId.New(),
            Title = "Symphony No. 1 in C major, Op. 21: I. Adagio molto",
            Mbid = Recording,
        };

        db.Recordings.Add(recording);

        db.MediaFiles.Add(new MediaFile
        {
            Id = MediaFileId.New(),
            Path = path,
            SizeBytes = 1024,
            LastModifiedUtc = DateTimeOffset.UtcNow,
            RecordingId = recording.Id,
            RecordingLookupUtc = byShop ? null : DateTimeOffset.UtcNow,
            IdentityDecidedUtc = DateTimeOffset.UtcNow,
            AcoustIdDecidedUtc = byShop ? null : DateTimeOffset.UtcNow,
            EnrichmentOutcome = byShop ? EnrichmentOutcome.LinkedByProvider : EnrichmentOutcome.LinkedByPerson,
        });

        await db.SaveChangesAsync(Token);
    }

    /// <summary>
    /// Identification's cheap path adopts an AcoustID straight out of a file's
    /// tags and never fingerprints it. Those rows have an identity and nothing to
    /// ask AcoustID with — and reopening the file here is the one thing this pass
    /// does not do, so they are recorded and skipped rather than crashing it.
    /// </summary>
    [Fact]
    public async Task AFileWithNoStoredFingerprintIsRecordedRatherThanReopened()
    {
        await SeedAsync(fingerprinted: false, ("Adopted/track.flac", Cluster(1)));

        var lookup = Answering(Recording);
        await EnrichAsync(Build(lookup, Classical()));

        await using var db = PostgresFixture.CreateContext(_connectionString);

        var row = await db.MediaFiles.AsNoTracking().SingleAsync(Token);

        Assert.Equal(0, lookup.Calls);
        Assert.Equal(EnrichmentOutcome.NoRecording, row.EnrichmentOutcome);
        Assert.NotNull(row.RecordingLookupUtc);
    }

    /// <summary>
    /// Every file sharing a cluster keeps the evidence, not just the one that asked.
    /// </summary>
    /// <remarks>
    /// The memo exists so five encodings of one track cost one lookup between
    /// them, and it used to hold the recording that lookup collapsed to. Holding
    /// AcoustID's whole answer instead is what lets the saving stay invisible:
    /// with the old shape, four of the five files would have had no stored
    /// evidence and the cache behind the Identify screen would have had a gap
    /// with no explanation in it.
    /// </remarks>
    [Fact]
    public async Task EveryFileSharingAClusterKeepsTheAnswerThatOneLookupBought()
    {
        await SeedAsync(
            ("Hart/Seesaw/01 - Nutbush.flac", Cluster(1)),
            ("Hart/Seesaw/01 - Nutbush.mp3", Cluster(1)),
            ("Compilations/Blues/07 - Nutbush.flac", Cluster(1)));

        var lookup = Answering(Recording);

        await EnrichAsync(Build(lookup, Collaboration()));

        Assert.Equal(1, lookup.Calls);

        await using var db = PostgresFixture.CreateContext(_connectionString);

        var rows = await db.MediaFiles.AsNoTracking().ToListAsync(Token);

        Assert.Equal(3, rows.Count);

        Assert.All(rows, row =>
        {
            Assert.NotNull(row.AcoustIdMatchesUtc);

            var matches = AcoustIdEvidence.Deserialise(row.AcoustIdMatchesJson);

            Assert.NotNull(matches);
            Assert.Equal(Recording, Assert.Single(Assert.Single(matches).Recordings).Id);
        });
    }

    /// <summary>
    /// A file with no fingerprint does not answer for every other file sharing its cluster.
    /// </summary>
    /// <remarks>
    /// The memo is keyed on the <i>cluster</i> and answers "what did AcoustID say
    /// about this audio". A file with no stored fingerprint cannot be asked
    /// about without reopening it, which this pass does not do — but that is a
    /// fact about one file's columns, not about the cluster, and recording it
    /// against the cluster makes the next file to share one inherit an answer
    /// nobody ever asked for.
    ///
    /// It went wrong twice over. The second file is never looked up, so it is
    /// filed as <c>NoRecording</c> despite carrying a perfectly good
    /// fingerprint; and since <i>it</i> has the columns that say a lookup was
    /// possible, that emptiness is written into its evidence column and believed
    /// for a week, which then stops the decision endpoint asking either.
    ///
    /// Seeded fingerprintless-first because the worklist is ordered by id and
    /// the ids are time-ordered, so insertion order is processing order. The
    /// other way round the memo is filled with the real answer and nothing is
    /// under test.
    /// </remarks>
    [Fact]
    public async Task AFingerprintlessFileDoesNotAnswerForTheClusterItShares()
    {
        await using (var db = PostgresFixture.CreateContext(_connectionString))
        {
            db.MediaFiles.Add(Pending("Tagged/01 - No fingerprint.flac", Cluster(1), false));
            await db.SaveChangesAsync(Token);

            db.MediaFiles.Add(Pending("Ripped/01 - Fingerprinted.flac", Cluster(1), true));
            await db.SaveChangesAsync(Token);
        }

        var lookup = Answering(Recording);

        await EnrichAsync(Build(lookup, Collaboration()));

        // Asked once — for the file that could be asked about.
        Assert.Equal(1, lookup.Calls);

        await using var after = PostgresFixture.CreateContext(_connectionString);

        var untouched = await after.MediaFiles.AsNoTracking()
            .SingleAsync(f => f.Path == "Tagged/01 - No fingerprint.flac", Token);

        Assert.Null(untouched.RecordingId);
        Assert.Null(untouched.AcoustIdMatchesJson);
        Assert.Equal(EnrichmentOutcome.NoRecording, untouched.EnrichmentOutcome);

        var linked = await after.MediaFiles.AsNoTracking()
            .SingleAsync(f => f.Path == "Ripped/01 - Fingerprinted.flac", Token);

        Assert.NotNull(linked.RecordingId);
        Assert.Equal(EnrichmentOutcome.Linked, linked.EnrichmentOutcome);

        var matches = AcoustIdEvidence.Deserialise(linked.AcoustIdMatchesJson);

        Assert.NotNull(matches);
        Assert.Equal(Recording, Assert.Single(Assert.Single(matches).Recordings).Id);
    }

    private static MediaFile Pending(string path, AcoustId cluster, bool fingerprinted) => new()
    {
        Id = MediaFileId.New(),
        Path = path,
        SizeBytes = 1024,
        LastModifiedUtc = DateTimeOffset.UtcNow,
        AcoustId = cluster,
        AcoustIdCheckedUtc = DateTimeOffset.UtcNow,
        AcoustIdOutcome = AcoustIdOutcome.Identified,
        Fingerprint = fingerprinted ? FingerprintFor(cluster) : null,
        FingerprintDuration = fingerprinted ? TimeSpan.FromMinutes(7) : null,
    };

    /// <summary>The file half of the worklist, which is what every caller here means.</summary>
    private static async Task<int> PendingAsync(ServiceProvider services) =>
        (await services.GetRequiredService<EnrichmentService>().CountPendingAsync(Token)).Files;

    /// <summary>
    /// The artist stage's reason for existing: an artist the catalogue already
    /// holds is described even though this run enriched no file that credits
    /// them.
    /// </summary>
    /// <remarks>
    /// <b>The one behaviour that distinguishes the stage's worklist from the
    /// obvious wiring.</b> Draining <c>Memo.Artists</c> — the set
    /// <c>CatalogueWriter</c> already fills — would describe only artists this
    /// run's files credited, so a library whose files are all enriched has an
    /// empty file worklist, touches no artists, and describes none of the
    /// thousands already sitting there. Keyed on the artist's own
    /// <c>LookupUtc</c>, the backlog and the new arrivals are one query.
    ///
    /// So: no media files at all here, and an artist row put in by hand the way
    /// an earlier run would have left it.
    /// </remarks>
    [Fact]
    public async Task AnArtistNoFileInThisRunCreditedIsStillDescribed()
    {
        await SeedArtistAsync(Karajan, "Karajan");

        var alias = new MusicBrainzAlias("Karajan", null, false, "Artist name");
        var catalogue = new StubCatalogue(recording: null, work: null, artist: Conductor() with { Aliases = [alias] });
        var services = Build(Answering(Recording), catalogue);

        await EnrichAsync(services);

        await using var db = PostgresFixture.CreateContext(_connectionString);
        var artist = await db.Artists.AsNoTracking().SingleAsync(Token);

        Assert.Equal(1, catalogue.ArtistCalls);

        // The lookup outranks the credit line that minted the row: this is the
        // artist's own record rather than what one sleeve printed.
        Assert.Equal("Herbert von Karajan", artist.Name);
        Assert.Equal("von Karajan, Herbert", artist.SortName);
        Assert.Equal("Person", artist.Type);
        Assert.Equal("AT", artist.Country);
        Assert.Equal(1908, artist.BeganYear);
        Assert.Equal(1989, artist.EndedYear);
        Assert.True(artist.Ended);
        Assert.Equal("classical, opera", artist.Genres);
        Assert.Equal([alias], ArtistAliases.Read(artist.AliasesJson));
        Assert.NotNull(artist.LookupUtc);
    }

    /// <summary>
    /// An artist with no photograph is stamped anyway, or the worklist never
    /// empties.
    /// </summary>
    /// <remarks>
    /// The fifth time this codebase has paid for the same lesson, after
    /// <c>AcoustIdCheckedUtc</c>, <c>RecordingLookupUtc</c>,
    /// <c>ReleaseLookupUtc</c> and <c>Artists.LookupUtc</c>. Keyed on
    /// <c>PortraitUrl</c> being null instead, the quarter of a library nobody
    /// has ever photographed — session players, small ensembles, most
    /// orchestras — is asked about on every run forever.
    ///
    /// Two artists in one batch and only one picture between them, so the
    /// stamp cannot be coming from "we found something".
    /// </remarks>
    [Fact]
    public async Task AnArtistWithNoPictureIsStampedJustAsOneWithAPictureIs()
    {
        await SeedArtistAsync(Karajan, "Karajan");
        await SeedArtistAsync(Berliner, "Berliner Philharmoniker");

        var portraits = new StubPortraits(
            (Karajan, "https://commons.wikimedia.org/wiki/Special:FilePath/Karajan.jpg"));

        var services = Build(
            Answering(Recording),
            new StubCatalogue(recording: null, work: null, artist: null),
            portraits);

        await EnrichAsync(services);

        await using (var db = PostgresFixture.CreateContext(_connectionString))
        {
            var rows = await db.Artists.AsNoTracking().ToListAsync(Token);

            Assert.All(rows, artist => Assert.NotNull(artist.PortraitLookupUtc));

            Assert.EndsWith(
                "Karajan.jpg",
                rows.Single(a => a.Mbid == Karajan).PortraitUrl ?? "",
                StringComparison.Ordinal);

            Assert.Null(rows.Single(a => a.Mbid == Berliner).PortraitUrl);
        }

        // And the second run asks nothing at all, which is what the stamp buys.
        await EnrichAsync(services);

        Assert.Equal(1, portraits.Calls);
    }

    /// <summary>
    /// The better picture wins, and only the artists worth paying for it get asked.
    /// </summary>
    /// <remarks>
    /// Two sources with two costs. Wikidata answers for a whole library in a
    /// dozen queries and is asked about everyone; Qobuz gives the picture a
    /// record shop would use and costs a request each against an allowance of
    /// 600 an hour, so it is asked only about the artists an album is billed to
    /// — 326 against 2,906 on the real catalogue, five minutes against five
    /// hours.
    ///
    /// The seed is the smallest thing that can tell the rule from its two
    /// plausible mistakes. Karajan is billed on a release the library holds and
    /// must get the press photograph <b>over</b> the Wikidata one, which is what
    /// stops the preference being written backwards. Mozart is credited on a
    /// recording and on no sleeve, and must keep his Wikidata picture <b>and
    /// never be asked about</b> — an implementation that asked Qobuz about
    /// everybody would pass every other assertion here and turn into a five-hour
    /// run against somebody's commercial API.
    /// </remarks>
    [Fact]
    public async Task ThePressPhotoWinsAndOnlyAlbumArtistsAreAskedForOne()
    {
        var karajan = await SeedBilledArtistAsync(Karajan, "Herbert von Karajan");
        await SeedArtistAsync(Mozart, "Mozart");

        var wikidata = new StubPortraits(
            (Karajan, "https://commons.wikimedia.org/wiki/Special:FilePath/Stadium.jpg"),
            (Mozart, "https://commons.wikimedia.org/wiki/Special:FilePath/Mozart.jpg"));

        var qobuz = new StubPortraits(
            (Karajan, "https://static.qobuz.com/images/artists/covers/large/karajan.jpg"));

        var services = Build(
            Answering(Recording),
            new StubCatalogue(recording: null, work: null, artist: null),
            wikidata,
            qobuz);

        await EnrichAsync(services);

        await using var db = PostgresFixture.CreateContext(_connectionString);
        var rows = await db.Artists.AsNoTracking().ToListAsync(Token);

        Assert.Equal(
            "https://static.qobuz.com/images/artists/covers/large/karajan.jpg",
            rows.Single(a => a.Mbid == Karajan).PortraitUrl);

        Assert.EndsWith(
            "Mozart.jpg",
            rows.Single(a => a.Mbid == Mozart).PortraitUrl ?? "",
            StringComparison.Ordinal);

        // The expensive source saw the billed artist and nobody else.
        Assert.Equal([Karajan], qobuz.Asked.Select(artist => artist.Id));

        // And the cheap one saw both, since it answers for whoever the other
        // cannot.
        Assert.Contains(Mozart, wikidata.Asked.Select(artist => artist.Id));

        // The name travels, because a source searched by name cannot use an id.
        Assert.Equal("Herbert von Karajan", Assert.Single(qobuz.Asked).Name);
        Assert.Equal(karajan, rows.Single(a => a.Mbid == Karajan).Id);
    }

    /// <summary>
    /// The stage works through more than one batch.
    /// </summary>
    /// <remarks>
    /// Three artists at a batch size of two, which is the smallest seed that can
    /// tell "loops correctly" from "ran once and stopped". Everything else here
    /// passes either way — and this codebase has already lost twenty-five
    /// minutes of a live run to a pipeline bug that every one- and two-item test
    /// sailed straight past, which is the whole reason this test exists rather
    /// than being obvious from reading the loop.
    /// </remarks>
    [Fact]
    public async Task ThePictureStageWorksThroughEveryBatchAndNotJustTheFirst()
    {
        await SeedArtistAsync(Karajan, "Karajan");
        await SeedArtistAsync(Berliner, "Berliner Philharmoniker");
        await SeedArtistAsync(Mozart, "Mozart");

        var portraits = new StubPortraits(
            (Karajan, "https://commons.wikimedia.org/wiki/Special:FilePath/Karajan.jpg"),
            (Berliner, "https://commons.wikimedia.org/wiki/Special:FilePath/Berliner.jpg"),
            (Mozart, "https://commons.wikimedia.org/wiki/Special:FilePath/Mozart.jpg"));

        var services = Build(
            Answering(Recording),
            new StubCatalogue(recording: null, work: null, artist: null),
            portraits);

        await EnrichAsync(services);

        // Two batches for three artists, and a third call to find the worklist
        // empty is not made — the claim that comes back empty ends the stage
        // before anything is asked.
        Assert.Equal(2, portraits.Calls);

        await using var db = PostgresFixture.CreateContext(_connectionString);
        var rows = await db.Artists.AsNoTracking().ToListAsync(Token);

        Assert.Equal(3, rows.Count);
        Assert.All(rows, artist => Assert.NotNull(artist.PortraitUrl));
    }

    /// <summary>
    /// A batch that failed is left for the next run, and does not spin.
    /// </summary>
    /// <remarks>
    /// Two things at once, and the second is why this test is worth more than it
    /// looks. Leaving the stamps null is the honest record — nothing is known
    /// about any of these artists, and an outage written down as "no pictures
    /// exist" would be believed forever.
    ///
    /// But the claim query is keyed on that same stamp, so a batch that fails
    /// without writing one is a batch the next iteration claims again. The
    /// stage has to <i>end</i> rather than continue, and the assertion that it
    /// does is the call count: the alternative is not a wrong answer but a pass
    /// that never finishes, hammering a service that has just failed.
    /// </remarks>
    [Fact]
    public async Task AFailedPictureLookupStampsNothingAndDoesNotRetryInTheSameRun()
    {
        await SeedArtistAsync(Karajan, "Karajan");
        await SeedArtistAsync(Berliner, "Berliner Philharmoniker");
        await SeedArtistAsync(Mozart, "Mozart");

        var portraits = new StubPortraits { Unavailable = true };

        var services = Build(
            Answering(Recording),
            new StubCatalogue(recording: null, work: null, artist: null),
            portraits);

        await EnrichAsync(services);

        // Three artists at a batch size of two is two batches' worth of work,
        // and the stage stopped after the first failure rather than working
        // through them.
        Assert.Equal(1, portraits.Calls);

        await using var db = PostgresFixture.CreateContext(_connectionString);
        var rows = await db.Artists.AsNoTracking().ToListAsync(Token);

        Assert.Equal(3, rows.Count);
        Assert.All(rows, artist => Assert.Null(artist.PortraitLookupUtc));
        Assert.All(rows, artist => Assert.Null(artist.PortraitUrl));
    }

    /// <summary>
    /// An article is kept with the link it came from, and an artist or album
    /// with none is stamped all the same.
    /// </summary>
    /// <remarks>
    /// Rule 1 for the article stage: most of a library has no Wikipedia page,
    /// and keyed on the text they would be asked about on every run. The album
    /// rides the same stage, keyed on its release group.
    /// </remarks>
    [Fact]
    public async Task AnArticleIsKeptWithItsLinkAndNoArticleIsStampedToo()
    {
        await SeedBilledArtistAsync(Karajan, "Karajan");
        await SeedArtistAsync(Berliner, "Berliner Philharmoniker");

        Mbid album;
        await using (var db = PostgresFixture.CreateContext(_connectionString))
        {
            album = (await db.ReleaseGroups.AsNoTracking().SingleAsync(Token)).Mbid!.Value;
        }

        var encyclopedia = new StubEncyclopedia(
            (Karajan, "Herbert von Karajan was an Austrian conductor.\n\nHe led the Berlin Philharmonic."),
            (album, "A recording of Mozart's fortieth."));

        var services = Build(
            Answering(Recording),
            new StubCatalogue(recording: null, work: null, artist: null),
            encyclopedia: encyclopedia);

        await EnrichAsync(services);

        await using (var db = PostgresFixture.CreateContext(_connectionString))
        {
            var rows = await db.Artists.AsNoTracking().ToListAsync(Token);

            Assert.All(rows, artist => Assert.NotNull(artist.BiographyLookupUtc));

            var karajan = rows.Single(a => a.Mbid == Karajan);
            Assert.StartsWith("Herbert von Karajan", karajan.BiographyText, StringComparison.Ordinal);
            Assert.StartsWith("https://en.wikipedia.org/wiki/", karajan.BiographyUrl, StringComparison.Ordinal);

            var berliner = rows.Single(a => a.Mbid == Berliner);
            Assert.Null(berliner.BiographyText);
            Assert.Null(berliner.BiographyUrl);

            var group = await db.ReleaseGroups.AsNoTracking().SingleAsync(Token);
            Assert.NotNull(group.ReviewLookupUtc);
            Assert.Equal("A recording of Mozart's fortieth.", group.ReviewText);
        }

        var asked = encyclopedia.Asked.Count;

        await EnrichAsync(services);

        Assert.Equal(asked, encyclopedia.Asked.Count);
    }

    /// <summary>An outage stamps nothing and ends the stage after one batch.</summary>
    [Fact]
    public async Task AFailedArticleLookupStampsNothing()
    {
        await SeedArtistAsync(Karajan, "Karajan");
        await SeedArtistAsync(Berliner, "Berliner Philharmoniker");
        await SeedArtistAsync(Mozart, "Mozart");

        var encyclopedia = new StubEncyclopedia { Unavailable = true };

        await EnrichAsync(Build(
            Answering(Recording),
            new StubCatalogue(recording: null, work: null, artist: null),
            encyclopedia: encyclopedia));

        // Three artists at a batch size of two: the first batch failed and the
        // second was never claimed.
        Assert.Equal(2, encyclopedia.Asked.Count);

        await using var db = PostgresFixture.CreateContext(_connectionString);

        Assert.All(
            await db.Artists.AsNoTracking().ToListAsync(Token),
            artist => Assert.Null(artist.BiographyLookupUtc));
    }

    /// <summary>
    /// An album's motion artwork is kept with where it came from, and an album
    /// with none is stamped all the same.
    /// </summary>
    /// <remarks>
    /// Rule 1 for the motion stage: most of a library has no video anywhere, and
    /// keyed on the video it would be asked about on every run. The album is
    /// asked about as its display edition — its title, billing line and barcode
    /// — with every other edition's barcode alongside.
    /// </remarks>
    [Fact]
    public async Task AnAlbumsMotionArtworkIsKeptAndAnAlbumWithNoneIsStampedToo()
    {
        await SeedBilledArtistAsync(Karajan, "Karajan");
        await SeedBilledArtistAsync(Berliner, "Berliner Philharmoniker");

        await using (var db = PostgresFixture.CreateContext(_connectionString))
        {
            var karajan = await db.Releases
                .SingleAsync(release => release.Files.Any(file => file.Path.StartsWith("Karajan/")), Token);
            karajan.Barcode = "0028941502124";

            db.Releases.Add(new Release
            {
                Id = ReleaseId.New(),
                Title = "Mozart: Symphony no. 40 (remastered)",
                ReleaseGroupId = karajan.ReleaseGroupId,
                Barcode = "0028947760012",
            });

            // A record nobody holds, as a discography browse mints them: no folder to write a video into.
            db.ReleaseGroups.Add(new ReleaseGroup { Id = ReleaseGroupId.New(), Title = "Unheld", Mbid = Unheld });

            await db.SaveChangesAsync(Token);
        }

        var motions = new StubMotions(("0028941502124", new AlbumMotionFound("1440", "us", "barcode", [1, 2])));

        var services = Build(
            Answering(Recording),
            new StubCatalogue(recording: null, work: null, artist: null),
            motions: motions);

        await EnrichAsync(services);

        Assert.Equal(2, motions.Asked.Count);

        var asked = motions.Asked.Single(album => album.Barcode == "0028941502124");
        Assert.Equal("Mozart: Symphony no. 40", asked.Title);
        Assert.Equal("Karajan", asked.Artist);
        Assert.Equal(new[] { "0028947760012" }, asked.Editions);

        Assert.Equal(1, services.GetRequiredService<EnrichmentService>().LastCompleted!.AlbumsAnimated);

        await using (var db = PostgresFixture.CreateContext(_connectionString))
        {
            var rows = await db.AlbumMotions.AsNoTracking().ToListAsync(Token);

            Assert.Equal(2, rows.Count);

            var found = rows.Single(row => row.Square is not null);
            Assert.Equal(new byte[] { 1, 2 }, found.Square);
            Assert.Equal("1440", found.AppleAlbumId);
            Assert.Equal("us", found.Storefront);
            Assert.Equal("barcode", found.MatchedBy);

            var none = rows.Single(row => row.Square is null);
            Assert.Null(none.AppleAlbumId);
        }

        Assert.Equal(0, (await services.GetRequiredService<EnrichmentService>().CountPendingAsync(Token)).Motion);

        await EnrichAsync(services);

        Assert.Equal(2, motions.Asked.Count);
    }

    /// <summary>
    /// An album nobody had a video of is asked about again a week later; one
    /// whose video was found never is.
    /// </summary>
    [Fact]
    public async Task AnAlbumWithNoMotionArtworkIsAskedAgainAfterAWeek()
    {
        await SeedBilledArtistAsync(Karajan, "Karajan");

        var motions = new StubMotions();
        var services = Build(Answering(Recording), new StubCatalogue(null, null), motions: motions);
        var enrichment = services.GetRequiredService<EnrichmentService>();

        await EnrichAsync(services);

        Assert.Single(motions.Asked);

        var settled = await enrichment.CountPendingAsync(Token);
        Assert.Equal(0, settled.Motion);

        await using (var db = PostgresFixture.CreateContext(_connectionString))
        {
            await db.AlbumMotions.ExecuteUpdateAsync(
                setters => setters.SetProperty(motion => motion.SavedUtc, DateTimeOffset.UtcNow.AddDays(-8)),
                Token);
        }

        var stale = await enrichment.CountPendingAsync(Token);
        Assert.Equal(1, stale.Motion);

        // In the total too, which is what enables the button.
        Assert.Equal(settled.Total + 1, stale.Total);

        await EnrichAsync(services);

        Assert.Equal(2, motions.Asked.Count);

        await using (var db = PostgresFixture.CreateContext(_connectionString))
        {
            await db.AlbumMotions.ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(motion => motion.Square, new byte[] { 1 })
                    .SetProperty(motion => motion.SavedUtc, DateTimeOffset.UtcNow.AddDays(-30)),
                Token);
        }

        Assert.Equal(0, (await enrichment.CountPendingAsync(Token)).Motion);
    }

    /// <summary>
    /// An album's booklets are kept with where they came from, the display
    /// edition is offered first, and an album with none is stamped all the same.
    /// </summary>
    [Fact]
    public async Task AnAlbumsBookletIsKeptAndAnAlbumWithNoneIsStampedToo()
    {
        await SeedBilledArtistAsync(Karajan, "Karajan");
        await SeedBilledArtistAsync(Berliner, "Berliner Philharmoniker");

        var other = new Mbid(Guid.CreateVersion7());
        Mbid held;

        await using (var db = PostgresFixture.CreateContext(_connectionString))
        {
            var karajan = await db.Releases
                .SingleAsync(release => release.Files.Any(file => file.Path.StartsWith("Karajan/")), Token);
            held = karajan.Mbid!.Value;

            // An edition nobody holds, minted earlier so only the rule puts the held one first.
            db.Releases.Add(new Release
            {
                Id = new ReleaseId(Guid.CreateVersion7(DateTimeOffset.UnixEpoch)),
                Mbid = other,
                Title = "Mozart: Symphony no. 40 (remastered)",
                ReleaseGroupId = karajan.ReleaseGroupId,
            });

            await db.SaveChangesAsync(Token);
        }

        var found = new AlbumBookletFound(
            other,
            [new BookletFile("11", [1, 1], "image/jpeg"), new BookletFile("12", [2, 2, 2], "image/png")],
            "0794881950324",
            [new BookletFile("82536", "%PDF-"u8.ToArray(), "application/pdf")]);

        var booklets = new StubBooklets((held, found));
        var services = Build(Answering(Recording), new StubCatalogue(null, null), booklets: booklets);

        await EnrichAsync(services);

        Assert.Equal(2, booklets.Asked.Count);

        var asked = booklets.Asked.Single(ask => ask.Editions.Contains(held));
        Assert.Equal(new[] { held, other }, asked.Editions);
        Assert.Equal("Karajan", asked.Album.Artist);

        Assert.Equal(1, services.GetRequiredService<EnrichmentService>().LastCompleted!.AlbumsWithBooklets);

        await using (var db = PostgresFixture.CreateContext(_connectionString))
        {
            var rows = await db.AlbumBooklets.AsNoTracking().Include(booklet => booklet.Files).ToListAsync(Token);

            Assert.Equal(2, rows.Count);

            var kept = rows.Single(row => row.Files.Count > 0);
            Assert.Equal(other, kept.ArchiveRelease);
            Assert.Equal("0794881950324", kept.QobuzAlbumId);
            Assert.Equal(
                new[] { (1, AlbumBookletFile.Archive, "11"), (2, AlbumBookletFile.Archive, "12"), (3, AlbumBookletFile.Qobuz, "82536") },
                kept.Files.OrderBy(file => file.Position).Select(file => (file.Position, file.Source, file.SourceId)).ToArray());

            var none = rows.Single(row => row.Files.Count == 0);
            Assert.Null(none.ArchiveRelease);
            Assert.Null(none.QobuzAlbumId);
        }

        var enrichment = services.GetRequiredService<EnrichmentService>();
        Assert.Equal(0, (await enrichment.CountPendingAsync(Token)).Booklets);

        await EnrichAsync(services);
        Assert.Equal(2, booklets.Asked.Count);

        // A week on, only the album with none is asked again, and it counts towards the button.
        await using (var db = PostgresFixture.CreateContext(_connectionString))
        {
            await db.AlbumBooklets.ExecuteUpdateAsync(
                setters => setters.SetProperty(booklet => booklet.SavedUtc, DateTimeOffset.UtcNow.AddDays(-8)),
                Token);
        }

        var stale = await enrichment.CountPendingAsync(Token);
        Assert.Equal(1, stale.Booklets);
        Assert.Equal(stale.Motion + stale.Banners + stale.Articles + stale.Discographies + stale.Portraits + stale.Artists + stale.Files + stale.Works + stale.Releases + 1, stale.Total);

        await EnrichAsync(services);
        Assert.Equal(3, booklets.Asked.Count);
    }

    /// <summary>
    /// Where two pressings are held, the one the album page shows — here the
    /// one with a stored sleeve — is offered first, whatever their order.
    /// </summary>
    [Fact]
    public async Task TheDisplayEditionIsOfferedFirstAmongHeldPressings()
    {
        await SeedBilledArtistAsync(Karajan, "Karajan");

        var shown = new Mbid(Guid.CreateVersion7());
        Mbid first;

        await using (var db = PostgresFixture.CreateContext(_connectionString))
        {
            var karajan = await db.Releases.SingleAsync(Token);
            first = karajan.Mbid!.Value;

            // Minted later, so ordered by id it would come second.
            var release = new Release
            {
                Id = ReleaseId.New(),
                Mbid = shown,
                Title = "Mozart: Symphony no. 40",
                ReleaseGroupId = karajan.ReleaseGroupId,
            };

            db.Releases.Add(release);
            db.ReleaseCovers.Add(new ReleaseCover
            {
                ReleaseId = release.Id,
                Bytes = [0xFF, 0xD8, 0xFF],
                MediaType = "image/jpeg",
                SavedUtc = DateTimeOffset.UtcNow,
            });
            db.MediaFiles.Add(new MediaFile
            {
                Id = MediaFileId.New(),
                Path = "Karajan/Symphony 40 (other pressing)/01.flac",
                SizeBytes = 1024,
                LastModifiedUtc = DateTimeOffset.UtcNow,
                ReleaseId = release.Id,
                ReleaseGroupId = karajan.ReleaseGroupId,
            });

            await db.SaveChangesAsync(Token);
        }

        var booklets = new StubBooklets();
        await EnrichAsync(Build(Answering(Recording), new StubCatalogue(null, null), booklets: booklets));

        Assert.Equal(new[] { shown, first }, Assert.Single(booklets.Asked).Editions);
    }

    /// <summary>
    /// An album that cannot be answered is skipped for the run, unstamped,
    /// and the albums after it are still asked; the next run asks it again.
    /// </summary>
    /// <remarks>
    /// The live failure: an album whose only edition sits on an archive.org
    /// node that answers 500 every time ended the stage on every run, at that
    /// album, and nothing after it was ever asked.
    /// </remarks>
    [Fact]
    public async Task AnAlbumWithNoAnswerIsSkippedAndTheRestAreStillAsked()
    {
        await SeedBilledArtistAsync(Karajan, "Karajan");
        await SeedBilledArtistAsync(Berliner, "Berliner Philharmoniker");

        Mbid dead;

        await using (var db = PostgresFixture.CreateContext(_connectionString))
        {
            dead = (await db.Releases
                .Where(release => release.Files.Any(file => file.Path.StartsWith("Karajan/")))
                .Select(release => release.Mbid)
                .SingleAsync(Token))!.Value;
        }

        var booklets = new StubBooklets { UnavailableFor = new HashSet<Mbid> { dead } };
        var services = Build(Answering(Recording), new StubCatalogue(null, null), booklets: booklets);
        var enrichment = services.GetRequiredService<EnrichmentService>();

        await EnrichAsync(services);

        Assert.Equal(2, booklets.Asked.Count);

        await using (var db = PostgresFixture.CreateContext(_connectionString))
        {
            // Only the album that was answered is stamped; the other's failure is
            // recorded, which is not an answer.
            var rows = await db.AlbumBooklets.AsNoTracking().ToListAsync(Token);
            Assert.Single(rows, row => row.FailedUtc is null);
            Assert.Single(rows, row => row.FailedUtc is not null);
        }

        Assert.Equal(1, (await enrichment.CountPendingAsync(Token)).Booklets);

        await EnrichAsync(services);

        Assert.Equal(3, booklets.Asked.Count);
        Assert.Contains(dead, booklets.Asked[^1].Editions);
    }

    /// <summary>
    /// An answer breaks the streak: four albums with no answer, never three in
    /// a row, do not end the stage.
    /// </summary>
    [Fact]
    public async Task AnAnswerBetweenFailuresResetsTheStreak()
    {
        var dead = new HashSet<Mbid>();
        string[] albums = ["Dead 1", "Dead 2", "Good 1", "Dead 3", "Dead 4", "Good 2"];

        foreach (var name in albums)
        {
            await SeedBilledArtistAsync(new Mbid(Guid.CreateVersion7()), name);
        }

        await using (var db = PostgresFixture.CreateContext(_connectionString))
        {
            foreach (var name in albums.Where(name => name.StartsWith("Dead", StringComparison.Ordinal)))
            {
                dead.Add((await db.Releases
                    .Where(release => release.Files.Any(file => file.Path.StartsWith(name + "/")))
                    .Select(release => release.Mbid)
                    .SingleAsync(Token))!.Value);
            }
        }

        var booklets = new StubBooklets { UnavailableFor = dead };
        var services = Build(Answering(Recording), new StubCatalogue(null, null), booklets: booklets);

        await EnrichAsync(services);

        Assert.Equal(6, booklets.Asked.Count);
        Assert.Equal(4, (await services.GetRequiredService<EnrichmentService>().CountPendingAsync(Token)).Booklets);
    }

    /// <summary>
    /// Albums failing in a row is an outage: the stage ends, and nothing is stamped.
    /// </summary>
    [Fact]
    public async Task ThreeAlbumsFailingInARowEndTheStage()
    {
        for (var index = 0; index < 4; index++)
        {
            await SeedBilledArtistAsync(new Mbid(Guid.CreateVersion7()), $"Orchestra {index}");
        }

        var booklets = new StubBooklets { Unavailable = true };
        var services = Build(Answering(Recording), new StubCatalogue(null, null), booklets: booklets);

        await EnrichAsync(services);

        Assert.Equal(3, booklets.Asked.Count);

        await using var db = PostgresFixture.CreateContext(_connectionString);

        // Failures recorded, no answer stamped.
        var rows = await db.AlbumBooklets.AsNoTracking().Include(booklet => booklet.Files).ToListAsync(Token);
        Assert.Equal(3, rows.Count);
        Assert.All(rows, row => Assert.NotNull(row.FailedUtc));
        Assert.All(rows, row => Assert.Empty(row.Files));
        Assert.Equal(4, (await services.GetRequiredService<EnrichmentService>().CountPendingAsync(Token)).Booklets);
    }

    /// <summary>
    /// Failed albums take turns, oldest failure first, so a fourth dead album
    /// is not left behind three that fail before it on every run.
    /// </summary>
    [Fact]
    public async Task FailedAlbumsTakeTurnsOldestFailureFirst()
    {
        for (var index = 0; index < 4; index++)
        {
            await SeedBilledArtistAsync(new Mbid(Guid.CreateVersion7()), $"Dead {index}");
        }

        var dead = new HashSet<Mbid>();

        await using (var db = PostgresFixture.CreateContext(_connectionString))
        {
            foreach (var mbid in await db.Releases.Select(release => release.Mbid).ToListAsync(Token))
            {
                dead.Add(mbid!.Value);
            }
        }

        var booklets = new StubBooklets { UnavailableFor = dead };
        var services = Build(Answering(Recording), new StubCatalogue(null, null), booklets: booklets);

        for (var run = 0; run < 3; run++) await EnrichAsync(services);

        Assert.Equal(9, booklets.Asked.Count);
        Assert.All(
            dead,
            edition => Assert.True(booklets.Asked.Count(ask => ask.Editions.Contains(edition)) >= 2));
    }

    /// <summary>A failure on an album with an expired "none" marks that row failed.</summary>
    [Fact]
    public async Task AFailureMarksAnExistingStampFailed()
    {
        await SeedBilledArtistAsync(Karajan, "Karajan");

        await using (var db = PostgresFixture.CreateContext(_connectionString))
        {
            db.AlbumBooklets.Add(new AlbumBooklet
            {
                ReleaseGroupId = await db.ReleaseGroups.Select(group => group.Id).SingleAsync(Token),
                SavedUtc = DateTimeOffset.UtcNow.AddDays(-8),
            });

            await db.SaveChangesAsync(Token);
        }

        var booklets = new StubBooklets { Unavailable = true };
        await EnrichAsync(Build(Answering(Recording), new StubCatalogue(null, null), booklets: booklets));

        await using (var db = PostgresFixture.CreateContext(_connectionString))
        {
            Assert.NotNull((await db.AlbumBooklets.AsNoTracking().SingleAsync(Token)).FailedUtc);
        }
    }

    /// <summary>
    /// Albums whose ask failed before are asked after every album nobody has
    /// asked about, so three dead ones cannot keep a new album from being asked.
    /// </summary>
    /// <remarks>
    /// The review's case: three albums the archive can never answer, first in
    /// id order, ended the stage at them on every run, and an album added
    /// later — a higher id — was never reached.
    /// </remarks>
    [Fact]
    public async Task AlbumsThatFailedBeforeAreAskedAfterNewOnes()
    {
        for (var index = 0; index < 3; index++)
        {
            await SeedBilledArtistAsync(new Mbid(Guid.CreateVersion7()), $"Dead {index}");
        }

        var dead = new HashSet<Mbid>();

        await using (var db = PostgresFixture.CreateContext(_connectionString))
        {
            foreach (var mbid in await db.Releases.Select(release => release.Mbid).ToListAsync(Token))
            {
                dead.Add(mbid!.Value);
            }
        }

        var booklets = new StubBooklets { UnavailableFor = dead };
        var services = Build(Answering(Recording), new StubCatalogue(null, null), booklets: booklets);

        await EnrichAsync(services);
        Assert.Equal(3, booklets.Asked.Count);

        await SeedBilledArtistAsync(new Mbid(Guid.CreateVersion7()), "Newcomer");

        await EnrichAsync(services);

        // The newcomer first, then the three dead ones, which end the stage again.
        Assert.Equal(7, booklets.Asked.Count);
        Assert.DoesNotContain(booklets.Asked[3].Editions, dead.Contains);
        Assert.Equal(3, (await services.GetRequiredService<EnrichmentService>().CountPendingAsync(Token)).Booklets);
    }

    /// <summary>An outage stamps nothing: not knowing is not "none".</summary>
    [Fact]
    public async Task AFailedMotionLookupStampsNothing()
    {
        await SeedBilledArtistAsync(Karajan, "Karajan");
        await SeedBilledArtistAsync(Berliner, "Berliner Philharmoniker");

        var motions = new StubMotions { Unavailable = true };
        var services = Build(Answering(Recording), new StubCatalogue(null, null), motions: motions);

        await EnrichAsync(services);

        // The first album's outage ended the stage; the second was never asked.
        Assert.Single(motions.Asked);

        await using var db = PostgresFixture.CreateContext(_connectionString);

        Assert.Empty(await db.AlbumMotions.AsNoTracking().ToListAsync(Token));
        Assert.Equal(2, (await services.GetRequiredService<EnrichmentService>().CountPendingAsync(Token)).Motion);
    }

    /// <summary>
    /// Only an artist a release is billed to is asked for a banner.
    /// </summary>
    /// <remarks>
    /// The source costs a request per artist, and a banner shows only on a page
    /// somebody opens. The unbilled artist is not stamped either: nobody asked.
    /// </remarks>
    [Fact]
    public async Task OnlyAnArtistBilledOnAReleaseIsAskedForABanner()
    {
        await SeedBilledArtistAsync(Karajan, "Karajan");
        await SeedArtistAsync(Berliner, "Berliner Philharmoniker");

        var banners = new StubBanners((Karajan, "https://r2.theaudiodb.com/images/media/artist/fanart/karajan.jpg"));

        await EnrichAsync(Build(
            Answering(Recording),
            new StubCatalogue(recording: null, work: null, artist: null),
            banners: banners));

        Assert.Equal([Karajan], banners.Asked);

        await using var db = PostgresFixture.CreateContext(_connectionString);
        var rows = await db.Artists.AsNoTracking().ToListAsync(Token);

        var karajan = rows.Single(a => a.Mbid == Karajan);
        Assert.NotNull(karajan.BannerLookupUtc);
        Assert.EndsWith("karajan.jpg", karajan.BannerUrl, StringComparison.Ordinal);

        Assert.Null(rows.Single(a => a.Mbid == Berliner).BannerLookupUtc);
    }

    /// <summary>
    /// A week-old "found nothing" is asked again; a fresh one, or one that found
    /// something, is not — for pictures, articles and banners alike.
    /// </summary>
    /// <remarks>
    /// Six followed artists here were stamped "no biography, no banner" on one
    /// day and, keyed on the stamp alone, would never have been asked again
    /// however much the sources learned. Karajan's answer is stale and empty,
    /// the orchestra's is empty but a day old, and Mozart's is stale but full.
    /// </remarks>
    [Fact]
    public async Task AWeekOldNothingFoundIsAskedAgain()
    {
        await SeedBilledArtistAsync(Karajan, "Karajan");
        await SeedBilledArtistAsync(Berliner, "Berliner Philharmoniker");
        await SeedBilledArtistAsync(Mozart, "Mozart");

        var stale = DateTimeOffset.UtcNow - EnrichmentService.NothingFoundRetryAfter - TimeSpan.FromDays(1);
        var fresh = DateTimeOffset.UtcNow - TimeSpan.FromDays(1);

        await using (var seed = PostgresFixture.CreateContext(_connectionString))
        {
            foreach (var artist in await seed.Artists.ToListAsync(Token))
            {
                var when = artist.Mbid == Berliner ? fresh : stale;

                artist.LookupUtc = when;
                artist.PortraitLookupUtc = when;
                artist.BiographyLookupUtc = when;
                artist.BannerLookupUtc = when;

                if (artist.Mbid == Mozart)
                {
                    artist.PortraitUrl = "https://commons.wikimedia.org/wiki/Special:FilePath/Mozart.jpg";
                    artist.BiographyText = "Wolfgang Amadeus Mozart was a composer.";
                    artist.BannerUrl = "https://r2.theaudiodb.com/images/media/artist/fanart/mozart.jpg";
                }
            }

            await seed.SaveChangesAsync(Token);
        }

        // Counted as the run will claim them, or the panel says nothing is
        // pending and disables the button that would ask.
        var pending = await Build(Answering(Recording), new StubCatalogue(null, null))
            .GetRequiredService<EnrichmentService>()
            .CountPendingAsync(Token);

        Assert.Equal(1, pending.Portraits);
        Assert.Equal(1 + 3, pending.Articles); // Karajan, and each seed's album
        Assert.Equal(1, pending.Banners);

        var portraits = new StubPortraits();
        var encyclopedia = new StubEncyclopedia();
        var banners = new StubBanners();

        await EnrichAsync(Build(
            Answering(Recording),
            new StubCatalogue(recording: null, work: null, artist: null),
            portraits,
            encyclopedia: encyclopedia,
            banners: banners));

        Assert.Equal([Karajan], portraits.Asked.Select(artist => artist.Id));
        Assert.Equal([Karajan], banners.Asked);
        Assert.Contains(Karajan, encyclopedia.Asked);
        Assert.DoesNotContain(Berliner, encyclopedia.Asked);
        Assert.DoesNotContain(Mozart, encyclopedia.Asked);

        // Asked again and still nothing: stamped afresh, so not asked next run.
        await using var db = PostgresFixture.CreateContext(_connectionString);
        var karajan = await db.Artists.AsNoTracking().SingleAsync(a => a.Mbid == Karajan, Token);

        Assert.True(karajan.PortraitLookupUtc > fresh);
        Assert.True(karajan.BiographyLookupUtc > fresh);
        Assert.True(karajan.BannerLookupUtc > fresh);
    }

    /// <summary>
    /// A second run asks nothing, because the stamp is the worklist.
    /// </summary>
    /// <remarks>
    /// The lesson <c>AcoustIdCheckedUtc</c>, <c>RecordingLookupUtc</c> and
    /// <c>ReleaseLookupUtc</c> each paid for separately, applied a fourth time.
    /// Keyed on a field the answer fills instead, every artist MusicBrainz holds
    /// no country for is re-asked about on every run forever.
    /// </remarks>
    [Fact]
    public async Task DescribingAnArtistTwiceCostsOneLookup()
    {
        await SeedArtistAsync(Karajan, "Karajan");

        var catalogue = new StubCatalogue(recording: null, work: null, artist: Conductor());
        var services = Build(Answering(Recording), catalogue);

        await EnrichAsync(services);
        await EnrichAsync(services);

        Assert.Equal(1, catalogue.ArtistCalls);
    }

    /// <summary>
    /// An artist MusicBrainz cannot describe is still stamped; one it could not
    /// be asked about is not.
    /// </summary>
    /// <remarks>
    /// The two halves of the bargain, and they must not be the same answer. "We
    /// asked and the artist has been deleted" is an answer and leaving it
    /// unstamped re-asks forever; "MusicBrainz did not respond" is not an answer
    /// and stamping it would silently give up on the row for good, since no
    /// endpoint clears this column.
    /// </remarks>
    [Fact]
    public async Task AnUnknownArtistIsStampedAndAnUnreachableOneIsNot()
    {
        await SeedArtistAsync(Karajan, "Karajan");

        var known = new StubCatalogue(recording: null, work: null, artist: null);
        await EnrichAsync(Build(Answering(Recording), known));

        await using (var db = PostgresFixture.CreateContext(_connectionString))
        {
            var artist = await db.Artists.AsNoTracking().SingleAsync(Token);

            Assert.NotNull(artist.LookupUtc);
            Assert.Null(artist.Country);
        }

        await SeedArtistAsync(Mozart, "Mozart");

        await EnrichAsync(Build(Answering(Recording), StubCatalogue.Unavailable()));

        await using (var db = PostgresFixture.CreateContext(_connectionString))
        {
            var mozart = await db.Artists.AsNoTracking().SingleAsync(a => a.Mbid == Mozart, Token);

            Assert.Null(mozart.LookupUtc);
        }
    }

    /// <summary>
    /// The pending count comes back split, because one noun cannot cover both.
    /// </summary>
    /// <remarks>
    /// The panel prints this, and it printed it as "identified files with no
    /// recording yet" — so on a library whose files are all enriched and whose
    /// artists are not, the sentence named the wrong thing entirely and sent a
    /// person to the wrong screen. <c>Total</c> stays the sum because the
    /// button's enable rule reads it.
    ///
    /// Six nouns now, and <b>one seeded artist is in four of them</b>: nobody
    /// has described them, looked for a picture or an article, or asked what
    /// they released. No banner, because no release is billed to them. Four
    /// separate services, four separate waits. Summing them would say "3" about one row, and folding them would
    /// put a stage costing seconds behind a number that used to mean forty-five
    /// minutes.
    ///
    /// The discography clause is the one that moved. It counted the followed set
    /// and this artist is not followed, so it read zero; the worklist is every
    /// artist with an MBID now, which is what makes an album findable without
    /// following its artist first.
    /// </remarks>
    [Fact]
    public async Task ThePendingCountSeparatesFilesFromArtists()
    {
        await SeedArtistAsync(Karajan, "Karajan");

        var services = Build(Answering(Recording), new StubCatalogue(null, null));
        var pending = await services.GetRequiredService<EnrichmentService>()
            .CountPendingAsync(Token);

        Assert.Equal(0, pending.Files);
        Assert.Equal(1, pending.Artists);
        Assert.Equal(1, pending.Portraits);
        Assert.Equal(1, pending.Discographies);
        Assert.Equal(1, pending.Articles);
        Assert.Equal(0, pending.Banners);
        Assert.Equal(4, pending.Total);
    }

    /// <summary>
    /// A blank name from MusicBrainz does not erase the one the credit line gave.
    /// </summary>
    /// <remarks>
    /// The provider sends <c>""</c> for absent text rather than null, and
    /// <c>Artists.Name</c> is <c>NOT NULL</c> — which <c>""</c> satisfies. The
    /// stamp goes on in the same save and no endpoint clears it, so an
    /// unguarded write loses the name for good.
    /// </remarks>
    [Fact]
    public async Task AnArtistWithNoNameInTheAnswerKeepsTheOneItHad()
    {
        await SeedArtistAsync(Karajan, "Karajan");

        var nameless = Conductor() with { Name = "", SortName = null, Country = "AT" };
        var services = Build(Answering(Recording), new StubCatalogue(null, null, artist: nameless));

        await EnrichAsync(services);

        await using var db = PostgresFixture.CreateContext(_connectionString);
        var artist = await db.Artists.AsNoTracking().SingleAsync(Token);

        Assert.Equal("Karajan", artist.Name);

        // The rest of the answer is still written: a blank name is one bad
        // field, not a reason to discard a whole description.
        Assert.Equal("AT", artist.Country);
        Assert.NotNull(artist.LookupUtc);
    }

    /// <summary>An artist row as a credit line would have left it: a name and an MBID.</summary>
    /// <summary>
    /// A member's bands are stored as links, and only to artists the library has.
    /// </summary>
    /// <remarks>
    /// The fact behind the "With the band" shelf. MusicBrainz credits a Dire
    /// Straits recording to the <i>group</i>, so a member reaches the catalogue
    /// only as the composer of the work and every one of the band's albums reads
    /// as somebody else covering them.
    ///
    /// Two artists are named and only one is seeded, because the interesting
    /// half is the one that is dropped: MusicBrainz knows every band a session
    /// player passed through, and minting a row for each would put artists with
    /// no tracks into a list whose whole promise is that it browses what you own.
    /// </remarks>
    [Fact]
    public async Task AMembersBandsAreLinkedButOnlyToArtistsTheLibraryHolds()
    {
        await SeedArtistAsync(Karajan, "Karajan");
        await SeedArtistAsync(Berliner, "Berliner Philharmoniker");

        var catalogue = new StubCatalogue(
            recording: null,
            work: null,
            artist: Conductor() with { Bands = [Berliner, Unheld] });

        await EnrichAsync(Build(Answering(Recording), catalogue));

        await using var db = PostgresFixture.CreateContext(_connectionString);

        var member = await db.Artists.AsNoTracking().SingleAsync(a => a.Mbid == Karajan, Token);
        var band = await db.Artists.AsNoTracking().SingleAsync(a => a.Mbid == Berliner, Token);

        var links = await db.Relationships
            .AsNoTracking()
            .Where(r => r.Type == RelationshipTargets.Member)
            .ToListAsync(Token);

        var link = Assert.Single(links);
        Assert.Equal(member.Id, link.ArtistId);
        Assert.Equal(band.Id.Value, link.TargetId);
        Assert.Equal(RelationshipTargets.Artist, link.SourceType);
        Assert.Equal(RelationshipTargets.Artist, link.TargetType);

        // Neither end is a recording or a work, which is what keeps these rows
        // invisible to every query that reaches relationships through those.
        Assert.Null(link.RecordingId);
        Assert.Null(link.WorkId);

        // The band nothing in the library is by was not minted.
        Assert.False(await db.Artists.AnyAsync(a => a.Mbid == Unheld, Token));
    }

    /// <summary>
    /// Re-asking an artist does not record the same membership twice.
    /// </summary>
    /// <remarks>
    /// There is no unique index on <c>Relationships</c>, and re-asking the whole
    /// artist worklist is a hand-written <c>UPDATE</c> clearing
    /// <c>LookupUtc</c> — the documented path, the same one
    /// <c>AcoustIdCheckedUtc</c> takes. So this method runs again over artists it
    /// has already described, and a membership counted twice would double a band
    /// on every screen that ever groups by it.
    /// </remarks>
    [Fact]
    public async Task ReAskingAnArtistDoesNotRecordTheSameBandTwice()
    {
        await SeedArtistAsync(Karajan, "Karajan");
        await SeedArtistAsync(Berliner, "Berliner Philharmoniker");

        var described = Conductor() with { Bands = [Berliner] };

        await EnrichAsync(Build(Answering(Recording), new StubCatalogue(recording: null, work: null, artist: described)));

        // Exactly what the documented re-ask does.
        await using (var reset = PostgresFixture.CreateContext(_connectionString))
        {
            foreach (var row in await reset.Artists.ToListAsync(Token)) row.LookupUtc = null;

            await reset.SaveChangesAsync(Token);
        }

        await EnrichAsync(Build(Answering(Recording), new StubCatalogue(recording: null, work: null, artist: described)));

        await using var db = PostgresFixture.CreateContext(_connectionString);

        Assert.Single(await db.Relationships
            .AsNoTracking()
            .Where(r => r.Type == RelationshipTargets.Member)
            .ToListAsync(Token));
    }

    private async Task SeedArtistAsync(Mbid mbid, string name)
    {
        await using var db = PostgresFixture.CreateContext(_connectionString);

        db.Artists.Add(new Artist { Id = ArtistId.New(), Name = name, Mbid = mbid });

        await db.SaveChangesAsync(Token);
    }

    /// <summary>
    /// An artist billed on a release the library holds a file of — which is what
    /// <c>CatalogueEndpoints.AlbumArtistsAsync</c> means by an album artist, and
    /// therefore who is worth a rationed press photograph.
    /// </summary>
    /// <remarks>
    /// The whole chain has to exist, not just the credit: the rule joins the
    /// credit to a <c>MediaFile</c> through the release, so a release nothing is
    /// held of is not an album anybody owns.
    /// </remarks>
    private async Task<ArtistId> SeedBilledArtistAsync(Mbid mbid, string name)
    {
        await using var db = PostgresFixture.CreateContext(_connectionString);

        var artist = new Artist { Id = ArtistId.New(), Name = name, Mbid = mbid };

        var group = new ReleaseGroup
        {
            Id = ReleaseGroupId.New(),
            Title = "Mozart: Symphony no. 40",
            Mbid = new Mbid(Guid.CreateVersion7()),
        };

        var release = new Release
        {
            Id = ReleaseId.New(),
            Title = "Mozart: Symphony no. 40",
            Mbid = new Mbid(Guid.CreateVersion7()),
            ReleaseGroupId = group.Id,
            TrackCount = 1,
            DiscCount = 1,
        };

        db.Artists.Add(artist);
        db.ReleaseGroups.Add(group);
        db.Releases.Add(release);

        db.ArtistCredits.Add(new ArtistCredit
        {
            Id = Guid.CreateVersion7(),
            ArtistId = artist.Id,
            ReleaseId = release.Id,
            Position = 0,
        });

        db.MediaFiles.Add(new MediaFile
        {
            Id = MediaFileId.New(),
            Path = $"{name}/Symphony 40/01.flac",
            SizeBytes = 1024,
            LastModifiedUtc = DateTimeOffset.UtcNow,
            ReleaseId = release.Id,
            ReleaseGroupId = group.Id,
        });

        await db.SaveChangesAsync(Token);

        return artist.Id;
    }

    /// <summary>Everything a credit line cannot carry, for one dead conductor.</summary>
    private static MusicBrainzArtist Conductor() =>
        new(
            Id: Karajan,
            Name: "Herbert von Karajan",
            SortName: "von Karajan, Herbert",
            Type: "Person",
            Disambiguation: null,
            Country: "AT",
            Gender: "Male",
            BeganYear: 1908,
            EndedYear: 1989,
            HasEnded: true,
            Genres: ["classical", "opera"],
            Bands: [],
            Aliases: []);

    /// <summary>
    /// The baseline. A followed artist's back catalogue is not a wanted list.
    /// </summary>
    /// <remarks>
    /// This is the decision the whole feature rests on. Monitoring everything a
    /// browse finds would leave the acquire shelf exactly as long as it is
    /// without the column — the work merely inverted, from choosing what you
    /// want into dismissing what you do not.
    ///
    /// <b>What draws the line is the record's date, not which browse found
    /// it.</b> Both records here predate the follow, so both are back catalogue
    /// however many times and from however many sources we are told about them.
    /// The rule this rests on used to be "is this the first browse", and
    /// <see cref="AShopAskedForTheFirstTimeDoesNotMonitorABackCatalogue"/> is the
    /// live failure that cost.
    /// </remarks>
    [Fact]
    public async Task ABackCatalogueIsNotAWantedList()
    {
        var artist = await SeedFollowedArtistAsync("Beth Hart", followedIn: 2013);

        var catalogue = new StubCatalogue(
            recording: null,
            work: null,
            discography: () =>
                [Released("Leave the Light On", 2003), Released("Bang Bang Boom Boom", 2012)]);

        await EnrichAsync(Build(Answering(Recording), catalogue));

        await using var db = PostgresFixture.CreateContext(_connectionString);

        var groups = await db.ReleaseGroups.AsNoTracking().OrderBy(g => g.Title).ToListAsync(Token);

        Assert.Equal(2, groups.Count);
        Assert.All(groups, group => Assert.False(group.Monitored));

        // Stamped, which is what makes the artist eligible for a later browse
        // rather than a permanent member of the worklist.
        var row = await db.Artists.AsNoTracking().SingleAsync(a => a.Id == artist, Token);
        Assert.NotNull(row.DiscographyLookupUtc);
    }

    /// <summary>
    /// A record released after somebody followed the artist is wanted by default.
    /// </summary>
    /// <remarks>
    /// The other half of <see cref="ABackCatalogueIsNotAWantedList"/>, and the
    /// half that could not exist until the discography worklist stopped being
    /// <c>DiscographyLookupUtc IS NULL</c>: with a single browse per artist
    /// forever, a record released after the follow is never heard of at all.
    ///
    /// <b>Two browses, but the second browse is not what decides it.</b> Both
    /// records are judged by their own dates, so the assertion would hold if
    /// they had arrived together; what the second browse is here to prove is
    /// that the pass asks again at all. The stamp is aged rather than the
    /// interval shortened, so what is under test is the shipped seven-day
    /// default and not a number invented here.
    /// </remarks>
    [Fact]
    public async Task ARecordReleasedAfterTheFollowIsMonitored()
    {
        var artist = await SeedFollowedArtistAsync("Joe Bonamassa");

        var released = new List<MusicBrainzReleaseGroup> { Released("Blues Deluxe", 2003) };

        var catalogue = new StubCatalogue(
            recording: null,
            work: null,
            discography: () => [.. released]);

        await EnrichAsync(Build(Answering(Recording), catalogue));

        await AgeDiscographyAsync(artist, TimeSpan.FromDays(30));

        released.Add(Released("Royal Tea", 2020));

        await EnrichAsync(Build(Answering(Recording), catalogue));

        await using var db = PostgresFixture.CreateContext(_connectionString);

        var groups = await db.ReleaseGroups.AsNoTracking().ToDictionaryAsync(g => g.Title, Token);

        Assert.Equal(2, groups.Count);

        // The one that was already there when they were followed stays a
        // baseline record; only the arrival is wanted.
        Assert.False(groups["Blues Deluxe"].Monitored);
        Assert.True(groups["Royal Tea"].Monitored);

        // And the artist really was asked twice — a test that passed because the
        // second pass skipped them entirely would prove nothing.
        Assert.Equal(2, catalogue.BrowseCalls);
    }

    /// <summary>
    /// An artist nobody follows is browsed too, and credited with what they released.
    /// </summary>
    /// <remarks>
    /// <b>The worklist was the followed set, and that was the whole of the
    /// complaint.</b> <c>ArtistCredit.ReleaseGroupId</c> is written by this
    /// browse and by nothing else, so an unfollowed artist's discography was not
    /// a cut list, it was an unfetched one — and no album by them could be found
    /// at all without following them first.
    ///
    /// Two things the follow flag still decides are asserted here to stay
    /// decided: a first browse monitors nothing whoever it is for, and the stamp
    /// goes on so the row leaves the worklist instead of being re-asked forever.
    /// The credit is the load-bearing assertion — <c>GetArtist</c> reads the
    /// discography through exactly that column, so a browse that wrote the group
    /// and not the credit would leave the page as empty as before.
    /// </remarks>
    [Fact]
    public async Task AnArtistNobodyFollowsIsStillBrowsed()
    {
        var artist = await SeedFollowedArtistAsync("Rory Gallagher", followed: false);

        var catalogue = new StubCatalogue(
            recording: null, work: null, discography: () => [Released("Irish Tour '74", 1974)]);

        await EnrichAsync(Build(Answering(Recording), catalogue));

        await using var db = PostgresFixture.CreateContext(_connectionString);

        var group = await db.ReleaseGroups
            .AsNoTracking()
            .SingleAsync(row => row.Title == "Irish Tour '74", Token);

        // A first browse is the baseline for anybody, followed or not.
        Assert.False(group.Monitored);

        Assert.True(await db.ArtistCredits.AnyAsync(
            credit => credit.ArtistId == artist && credit.ReleaseGroupId == group.Id,
            Token));

        Assert.NotNull(await db.Artists
            .AsNoTracking()
            .Where(row => row.Id == artist)
            .Select(row => row.DiscographyLookupUtc)
            .SingleAsync(Token));
    }

    /// <summary>
    /// A record MusicBrainz stops crediting loses its credit on the next browse.
    /// </summary>
    /// <remarks>
    /// Marc Broussard's <i>Carencro</i> was two release groups, one holding the
    /// files and the other listed as missing beside it. Merging them on
    /// MusicBrainz fixed nothing here while the re-browse only ever added. The
    /// empty third browse is the other half: that is also what an artist 404
    /// looks like, and it must not take the discography with it. The fourth is a
    /// mirror mid-replication, whose prefix must not either — pruned, the next
    /// full browse would re-add the back catalogue as arrivals and monitor it.
    /// </remarks>
    [Fact]
    public async Task ARecordMusicBrainzNoLongerCreditsLeavesTheDiscography()
    {
        var artist = await SeedFollowedArtistAsync("Marc Broussard");

        var released = new List<MusicBrainzReleaseGroup>
        {
            Released("Carencro", 2004),
            Released("Carencro (duplicate)", 2004),
        };

        var catalogue = new StubCatalogue(
            recording: null,
            work: null,
            discography: () => [.. released]);

        await EnrichAsync(Build(Answering(Recording), catalogue));

        await AgeDiscographyAsync(artist, TimeSpan.FromDays(30));
        released.RemoveAt(1);
        await EnrichAsync(Build(Answering(Recording), catalogue));

        async Task<List<string>> CreditedAsync()
        {
            await using var db = PostgresFixture.CreateContext(_connectionString);

            return await db.ArtistCredits
                .Where(credit => credit.ArtistId == artist && credit.ReleaseGroupId != null)
                .Join(db.ReleaseGroups, credit => credit.ReleaseGroupId, group => group.Id, (_, group) => group.Title)
                .ToListAsync(Token);
        }

        Assert.Equal(["Carencro"], await CreditedAsync());

        await AgeDiscographyAsync(artist, TimeSpan.FromDays(30));
        released.Clear();
        await EnrichAsync(Build(Answering(Recording), catalogue));

        Assert.Equal(["Carencro"], await CreditedAsync());

        // A short browse: Carencro is past the cut, and must not be read as gone.
        await AgeDiscographyAsync(artist, TimeSpan.FromDays(30));
        released.Add(Released("Must Be the Water", 2024));
        catalogue.BrowseComplete = false;
        await EnrichAsync(Build(Answering(Recording), catalogue));

        Assert.Equal(["Carencro", "Must Be the Water"], (await CreditedAsync()).Order());
        Assert.Equal(4, catalogue.BrowseCalls);
    }

    /// <summary>
    /// An artist with no files at all, which is the case following exists for.
    /// </summary>
    /// <remarks>
    /// <paramref name="followed"/> defaults to true because that is what most of
    /// these tests are about. False is the other half of the fifth worklist:
    /// since it widened past the followed set, that artist is on it too — see
    /// <see cref="AnArtistNobodyFollowsIsStillBrowsed"/>.
    /// </remarks>
    /// <summary>An artist somebody follows, and the year they started.</summary>
    /// <param name="followedIn">
    /// The year <c>FollowedUtc</c> lands in, which is the line
    /// <c>Discography.IsNewRelease</c> draws. Records dated before it are back
    /// catalogue; records dated at or after it are new releases. Stated per test
    /// rather than defaulted to now, because a test that followed "today" could
    /// only ever assert about records dated this year.
    /// </param>
    private async Task<ArtistId> SeedFollowedArtistAsync(
        string name,
        bool followed = true,
        int followedIn = 2010)
    {
        await using var db = PostgresFixture.CreateContext(_connectionString);

        var artist = new Artist
        {
            Id = ArtistId.New(),
            Name = name,
            SortName = name,
            Mbid = new Mbid(Guid.CreateVersion7()),
            Followed = followed,
            FollowedUtc = followed
                ? new DateTimeOffset(followedIn, 1, 1, 0, 0, 0, TimeSpan.Zero)
                : null,
        };

        db.Artists.Add(artist);
        await db.SaveChangesAsync(Token);

        return artist.Id;
    }

    /// <summary>Puts a discography far enough in the past that the pass will ask again.</summary>
    private async Task AgeDiscographyAsync(ArtistId artist, TimeSpan by)
    {
        await using var db = PostgresFixture.CreateContext(_connectionString);

        var row = await db.Artists.SingleAsync(a => a.Id == artist, Token);
        row.DiscographyLookupUtc = row.DiscographyLookupUtc!.Value - by;

        await db.SaveChangesAsync(Token);
    }

    /// <summary>
    /// One release group, as the browse returns it.
    /// </summary>
    /// <remarks>
    /// <b>The id is derived from the title, because MusicBrainz's ids are
    /// stable.</b> A fresh <c>Guid</c> per call models a catalogue that changes a
    /// record's identity between two browses, which is not a thing that happens —
    /// and it breaks any test that browses twice in a way that looks like a
    /// production bug: the second browse fails to recognise the group the first
    /// one wrote, <c>UpsertGroupAsync</c> finds nothing by the new id, and a
    /// duplicate is minted before the stage under test has run at all.
    ///
    /// Derived rather than hoisted into each fixture, so the next two-run test
    /// does not have to know this. The digest is a convenience for generating
    /// sixteen stable bytes from a string; nothing here is a security boundary.
    /// </remarks>
    private static MusicBrainzReleaseGroup Released(string title, int year) =>
        new(
            new Mbid(new Guid(System.Security.Cryptography.SHA256
                .HashData(System.Text.Encoding.UTF8.GetBytes(title))
                .AsSpan(0, 16))),
            title,
            "Album",
            [],
            year);

    /// <summary>
    /// A record only the shop knows about reaches the discography.
    /// </summary>
    /// <remarks>
    /// The point of the whole discovery stage: MusicBrainz learns about a record
    /// when an editor adds it, and a shop lists it on release day. It is minted
    /// with no MBID and no type, because the shop stated neither — and on a first
    /// browse it is still unmonitored, since the baseline rule does not care
    /// which source a record came from.
    /// </remarks>
    [Fact]
    public async Task ARecordOnlyTheShopKnowsAboutReachesTheDiscography()
    {
        await SeedFollowedArtistAsync("Beth Hart", followedIn: 2020);

        var catalogue = new StubCatalogue(
            recording: null, work: null, discography: () => [Released("Leave the Light On", 2003)]);

        var shop = new StubDiscovery(
            new DiscoveredRelease("War In My Mind", 2019, "0810020502138", "abc", null, 12, false, 16, 44.1));

        await EnrichAsync(Build(Answering(Recording), catalogue, releases: shop));

        await using var db = PostgresFixture.CreateContext(_connectionString);

        var minted = await db.DiscoveredRecords
            .AsNoTracking()
            .SingleAsync(record => record.Title == "War In My Mind", Token);

        Assert.Equal(2019, minted.Year);

        // Released before they were followed, so it is back catalogue whatever
        // named it — the shop half reads the same rule as the MusicBrainz half.
        Assert.False(minted.Monitored);

        // Every fact the shop stated, kept. The barcode is the one that matters:
        // it is how a later pass recognises this as a record MusicBrainz has
        // since described, and the path this replaced dropped it.
        Assert.Equal("0810020502138", minted.Barcode);
        Assert.Equal("abc", minted.SourceId);
        Assert.Equal(12, minted.TrackCount);
        Assert.False(minted.HiRes);
        Assert.Equal(16, minted.MaximumBitDepth);
        Assert.Equal(44.1, minted.MaximumSamplingRate);

        // And it is not in the catalogue's own album table, which is the whole
        // point: a shop's row is a question, not a record the catalogue holds.
        Assert.False(await db.ReleaseGroups.AnyAsync(g => g.Title == "War In My Mind", Token));

        // The MusicBrainz half is untouched beside it.
        Assert.True(await db.ReleaseGroups.AnyAsync(g => g.Title == "Leave the Light On", Token));
    }

    /// <summary>
    /// A shop rewording its own title updates the row rather than adding one.
    /// </summary>
    /// <remarks>
    /// <b>The failure this key exists to stop, and it is not hypothetical.</b>
    /// Measured on this library, one artist's shelf carried both "Mendelssohn
    /// &amp; Bruch: Violin Concertos" and "Mendelssohn/Bruch: Violin Concertos
    /// (Bonus Track Version)" — one album, listed twice, because the old path
    /// recognised a record by its title. Worse than the duplicate: the second
    /// arrives after the baseline, so it is marked wanted.
    ///
    /// Two runs, because within one the row is in the change tracker and the
    /// question is whether it is found in the database on a later pass.
    /// </remarks>
    [Fact]
    public async Task AShopRewordingATitleUpdatesTheRowRatherThanAddingOne()
    {
        var artist = await SeedFollowedArtistAsync("Beth Hart", followedIn: 2020);

        var catalogue = new StubCatalogue(recording: null, work: null, discography: () => []);

        await EnrichAsync(Build(
            Answering(Recording),
            catalogue,
            releases: new StubDiscovery(
                new DiscoveredRelease("War In My Mind", 2019, null, "abc", null, 12))));

        await AgeDiscographyAsync(artist, TimeSpan.FromDays(30));

        await EnrichAsync(Build(
            Answering(Recording),
            catalogue,
            releases: new StubDiscovery(new DiscoveredRelease(
                "War In My Mind (Deluxe)", 2019, "0810020502138", "abc", "art", 14, true, 24, 96))));

        await using var db = PostgresFixture.CreateContext(_connectionString);

        var row = Assert.Single(await db.DiscoveredRecords.AsNoTracking().ToListAsync(Token));

        // The shop's own facts are theirs to restate.
        Assert.Equal("War In My Mind (Deluxe)", row.Title);
        Assert.Equal("0810020502138", row.Barcode);
        Assert.Equal("art", row.CoverUrl);
        Assert.Equal(14, row.TrackCount);
        Assert.True(row.HiRes);
        Assert.Equal(24, row.MaximumBitDepth);
        Assert.Equal(96, row.MaximumSamplingRate);

        // And it is still the row the first browse wrote, so a reworded title
        // cannot make a record you have always known about look newly arrived.
        Assert.False(row.Monitored);
    }

    /// <summary>
    /// A shop's copy of a record MusicBrainz already names never reaches the catalogue.
    /// </summary>
    /// <remarks>
    /// <b>The shop's row is stored, and that is not the same as being shown.</b>
    /// Recognising it is <c>Discography.IsGap</c>'s job and it runs where the
    /// shelf is built — so what this asserts is the half that is this stage's
    /// own: whatever a shop says, the catalogue's album table gains nothing.
    /// Until this table existed the copy was minted as a second release group
    /// and stayed on the shelf forever, because nothing could ever mark it held.
    ///
    /// <b>Two runs on purpose.</b> On a later run the record exists only in the
    /// database and the stage has to read it back — and it also guards the
    /// browse itself: when this was first written the helper minted a fresh MBID
    /// per call, so the second browse duplicated its own record before discovery
    /// ran at all. The surviving row's title is checked for that reason.
    /// </remarks>
    [Fact]
    public async Task AShopsCopyOfARecordAlreadyHeldDoesNotReachTheCatalogue()
    {
        var artist = await SeedFollowedArtistAsync("Joe Bonamassa");

        var catalogue = new StubCatalogue(
            recording: null, work: null, discography: () => [Released("Blues Deluxe", 2003)]);

        await EnrichAsync(Build(Answering(Recording), catalogue));

        await AgeDiscographyAsync(artist, TimeSpan.FromDays(30));

        var shop = new StubDiscovery(
            new DiscoveredRelease("Blues DeLuxe", 2004, null, "x", null, 11));

        await EnrichAsync(Build(Answering(Recording), catalogue, releases: shop));

        await using var db = PostgresFixture.CreateContext(_connectionString);

        var group = Assert.Single(await db.ReleaseGroups.AsNoTracking().ToListAsync(Token));

        // MusicBrainz's spelling stands, and it is the only album row there is.
        Assert.Equal("Blues Deluxe", group.Title);

        // The shop's answer is kept as what it is — a question, on its own table,
        // where the rule that hides it can change without re-asking the shop.
        var row = Assert.Single(await db.DiscoveredRecords.AsNoTracking().ToListAsync(Token));
        Assert.Equal("Blues DeLuxe", row.Title);
    }

    /// <summary>
    /// A record the shop lists, released after you followed somebody, is wanted.
    /// </summary>
    /// <remarks>
    /// The shop half reads the same rule as the MusicBrainz half and from the
    /// same column, which is the point of putting the rule in
    /// <c>Discography.IsNewRelease</c> rather than at each call site: two
    /// definitions of "new release" in one feature is the drift that produced
    /// <see cref="AShopAskedForTheFirstTimeDoesNotMonitorABackCatalogue"/>.
    /// </remarks>
    [Fact]
    public async Task ARecordTheShopListsAfterTheFollowIsMonitored()
    {
        await SeedFollowedArtistAsync("Beth Hart", followedIn: 2010);

        var catalogue = new StubCatalogue(recording: null, work: null, discography: () => []);

        var shop = new StubDiscovery(
            new DiscoveredRelease("War In My Mind", 2019, null, "x", null, 12));

        await EnrichAsync(Build(Answering(Recording), catalogue, releases: shop));

        await using var db = PostgresFixture.CreateContext(_connectionString);

        var minted = await db.DiscoveredRecords.AsNoTracking().SingleAsync(Token);

        Assert.Equal("War In My Mind", minted.Title);
        Assert.True(minted.Monitored);
    }

    /// <summary>
    /// A shop asked for the first time about an artist MusicBrainz has already
    /// answered for does not mark their whole back catalogue wanted.
    /// </summary>
    /// <remarks>
    /// <b>The live failure, and it is the reason monitoring stopped keying on a
    /// browse.</b> Monitoring used to be <c>DiscographyLookupUtc is null</c> —
    /// a first browse lays the baseline, a later one marks arrivals. That stamp
    /// belongs to MusicBrainz. So the day a second source was first asked about
    /// artists MusicBrainz had answered for hours earlier, the stamp said "later
    /// browse" and the shop's first answer — an entire back catalogue — was read
    /// as arrivals. Measured on this installation: <b>1,224 rows across 28
    /// followed artists, every artist's count equal to their total</b>, which is
    /// the shape that gives it away. Nothing had been released.
    ///
    /// The shape is reproduced exactly: a MusicBrainz browse that stamps the
    /// artist, then a second run where the shop answers for the first time with
    /// records older than the follow. Under the old rule every one of them comes
    /// back <c>Monitored</c>; under
    /// <c>Discography.IsNewRelease</c> the dates decide and none of them does.
    ///
    /// <b>A dated record and an undated one are both asserted</b>, because the
    /// old rule marked both and the two are refused for different reasons — one
    /// by its year, one because an absent date is not a new release.
    /// </remarks>
    [Fact]
    public async Task AShopAskedForTheFirstTimeDoesNotMonitorABackCatalogue()
    {
        var artist = await SeedFollowedArtistAsync("Buddy Guy", followedIn: 2026);

        var catalogue = new StubCatalogue(
            recording: null,
            work: null,
            discography: () => [Released("Damn Right, I've Got the Blues", 1991)]);

        // The first run is MusicBrainz's alone — no shop is wired in, which is
        // precisely the state this installation was in when the stamp went on.
        await EnrichAsync(Build(Answering(Recording), catalogue));

        await AgeDiscographyAsync(artist, TimeSpan.FromDays(30));

        // Now the shop answers for the first time, with a back catalogue.
        var shop = new StubDiscovery(
            new DiscoveredRelease("A Man and the Blues", 1968, null, "a", null, 11),
            new DiscoveredRelease("Stone Crazy", null, null, "b", null, 8));

        await EnrichAsync(Build(Answering(Recording), catalogue, releases: shop));

        await using var db = PostgresFixture.CreateContext(_connectionString);

        var rows = await db.DiscoveredRecords.AsNoTracking().ToListAsync(Token);

        Assert.Equal(2, rows.Count);

        // The assertion the bug was visible as: every row wanted, none released.
        Assert.All(rows, row => Assert.False(row.Monitored));
    }

    /// <summary>
    /// A single the shop lists is written down, and cut where the shelf is built.
    /// </summary>
    /// <remarks>
    /// <b>The pass judges nothing.</b> Whether a one-track promo is worth a tile
    /// is <c>Discography.MinimumTracksToOffer</c>'s question, and that number is
    /// a knob — applied here it would be a threshold frozen at whatever it was
    /// the day each artist was first browsed, and lowering it later would find
    /// nothing to lower it over. So the row is stored and
    /// <c>DiscographyTests</c> owns the cut.
    /// </remarks>
    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    [InlineData(null)]
    public async Task EveryRecordAShopNamesIsWrittenDownWhateverItsSize(int? tracks)
    {
        await SeedFollowedArtistAsync("Beth Hart");

        var catalogue = new StubCatalogue(recording: null, work: null, discography: () => []);

        var shop = new StubDiscovery(
            new DiscoveredRelease("Something", 2019, null, "x", null, tracks));

        await EnrichAsync(Build(Answering(Recording), catalogue, releases: shop));

        await using var db = PostgresFixture.CreateContext(_connectionString);

        var row = Assert.Single(await db.DiscoveredRecords.AsNoTracking().ToListAsync(Token));
        Assert.Equal(tracks, row.TrackCount);
    }

    /// <summary>
    /// A record with no id from its own source is not written at all.
    /// </summary>
    /// <remarks>
    /// The one thing this stage does refuse, and it is not a filter on what the
    /// shelf may show: without the source's own id there is no key to update the
    /// row under, so the next browse mints a second one the moment the shop
    /// rewords the title — which is the failure the whole table is keyed to
    /// avoid.
    /// </remarks>
    [Fact]
    public async Task ARecordWithNoSourceIdIsNotWrittenDown()
    {
        await SeedFollowedArtistAsync("Beth Hart");

        var catalogue = new StubCatalogue(recording: null, work: null, discography: () => []);

        var shop = new StubDiscovery(
            new DiscoveredRelease("Something", 2019, null, null, null, 12));

        await EnrichAsync(Build(Answering(Recording), catalogue, releases: shop));

        await using var db = PostgresFixture.CreateContext(_connectionString);

        Assert.Empty(await db.DiscoveredRecords.AsNoTracking().ToListAsync(Token));
    }

    /// <summary>
    /// A shop being down must not cost the answer MusicBrainz already gave.
    /// </summary>
    /// <remarks>
    /// The browse has succeeded by the time discovery runs, and the artist is
    /// about to be stamped. Letting the shop's failure escape would discard a
    /// perfectly good discography, leave the stamp unwritten and re-ask for both
    /// on every run — which is the failure <c>BetterPictureAsync</c> already
    /// records in its own words, where a Qobuz outage meant no artist got a
    /// picture at all.
    /// </remarks>
    [Fact]
    public async Task AShopBeingDownDoesNotCostTheMusicBrainzAnswer()
    {
        var artist = await SeedFollowedArtistAsync("Beth Hart");

        var catalogue = new StubCatalogue(
            recording: null, work: null, discography: () => [Released("Leave the Light On", 2003)]);

        var shop = new StubDiscovery { Unavailable = true };

        await EnrichAsync(Build(Answering(Recording), catalogue, releases: shop));

        await using var db = PostgresFixture.CreateContext(_connectionString);

        var kept = await db.ReleaseGroups.AsNoTracking().SingleAsync(Token);
        Assert.Equal("Leave the Light On", kept.Title);

        // Stamped, so the pass converges rather than re-asking MusicBrainz forever
        // because a shop was briefly unreachable.
        var row = await db.Artists.AsNoTracking().SingleAsync(a => a.Id == artist, Token);
        Assert.NotNull(row.DiscographyLookupUtc);

        Assert.Equal(1, shop.Calls);
    }

    /// <summary>
    /// An expired shop credential costs a log line, not the pass.
    /// </summary>
    /// <remarks>
    /// <b>The case an outage test cannot reach.</b> <c>QobuzClient</c> treats
    /// only 429, 408 and 5xx as transient; every other non-2xx — 401 among them —
    /// is a rejection, and a user auth token taken from a signed-in web player
    /// session expires as a matter of course. Caught too narrowly, that exception
    /// escapes to <c>DrainAsync</c>, which rethrows rejections on purpose, and
    /// the whole run aborts — after the unsaved scope has already thrown away
    /// this artist's groups, credits and stamp.
    ///
    /// So this asserts the same three things the outage test does, for the other
    /// exception type: the MusicBrainz answer survives, the artist is stamped,
    /// and the pass reaches its end.
    /// </remarks>
    [Fact]
    public async Task AnExpiredShopCredentialDoesNotAbortThePass()
    {
        var artist = await SeedFollowedArtistAsync("Beth Hart");

        var catalogue = new StubCatalogue(
            recording: null, work: null, discography: () => [Released("Leave the Light On", 2003)]);

        var shop = new StubDiscovery { Rejected = true };

        // EnrichAsync asserts the pass finished rather than aborting.
        await EnrichAsync(Build(Answering(Recording), catalogue, releases: shop));

        await using var db = PostgresFixture.CreateContext(_connectionString);

        var kept = await db.ReleaseGroups.AsNoTracking().SingleAsync(Token);
        Assert.Equal("Leave the Light On", kept.Title);

        var row = await db.Artists.AsNoTracking().SingleAsync(a => a.Id == artist, Token);
        Assert.NotNull(row.DiscographyLookupUtc);

        Assert.Equal(1, shop.Calls);
    }

    /// <summary>
    /// Everybody MusicBrainz links is kept, qualifiers and all, and none of them
    /// becomes an artist the credit rule did not choose.
    /// </summary>
    [Fact]
    public async Task EveryLinkMusicBrainzStatesIsKeptWithoutMintingAnArtist()
    {
        await SeedAsync(("Karajan/Beethoven 5/01 - Allegro.flac", Cluster(1)));

        var producer = Mb("a1b2c3d4-e5f6-4a7b-8c9d-0e1f2a3b4c5d");

        var services = Build(
            Answering(Recording),
            new StubCatalogue(
                recording: RecordingWith(
                    credits: [Credit(Mozart, "Wolfgang Amadeus Mozart")],
                    relations:
                    [
                        Relation("conductor", Karajan, "Herbert von Karajan", "Person"),
                        new MusicBrainzRelation(
                            "instrument", "violin", Soloist, "Anne-Sophie Mutter", null, "Person", null,
                            ["violin", "solo"]),
                        Relation("producer", producer, "Michel Glotz", "Person"),
                    ]),
                work: WorkWith(
                [
                    Relation("composer", Mozart, "Wolfgang Amadeus Mozart", "Person"),
                    Relation("lyricist", Karajan, "Herbert von Karajan", "Person"),
                ])));

        await EnrichAsync(services);

        await using var db = PostgresFixture.CreateContext(_connectionString);

        var onRecording = await db.Contributions.AsNoTracking()
            .Where(c => c.RecordingId != null)
            .OrderBy(c => c.Position)
            .ToListAsync(Token);

        Assert.Equal(["conductor", "instrument", "producer"], onRecording.Select(c => c.Type));
        Assert.Equal("violin, solo", onRecording[1].Attributes);
        Assert.Equal(Soloist, onRecording[1].ArtistMbid);
        Assert.Equal("Michel Glotz", onRecording[2].Name);

        var onWork = await db.Contributions.AsNoTracking()
            .Where(c => c.WorkId != null)
            .OrderBy(c => c.Position)
            .ToListAsync(Token);

        Assert.Equal(["composer", "lyricist"], onWork.Select(c => c.Type));

        // Who gets a page is unchanged: the soloist and the producer are facts
        // about the record, not artists in the list.
        var artists = await db.Artists.AsNoTracking().Select(a => a.Mbid).ToListAsync(Token);
        Assert.DoesNotContain(artists, mbid => mbid == Soloist || mbid == producer);
    }

    /// <summary>
    /// A recording described before genres were asked for is described again,
    /// once, and the answer it brings stays.
    /// </summary>
    [Fact]
    public async Task AHeldRecordingDescribedBeforeGenresIsDescribedAgainOnce()
    {
        await SeedLinkedAsync();

        var catalogue = new StubCatalogue(
            recording: RecordingWith([Credit(Mozart, "Wolfgang Amadeus Mozart")], []) with
            {
                Genres = ["classical", "orchestral"],
                Isrcs = ["DEF057400010", "DEF057400010", "GBAYE0000001"],
            },
            work: WorkWith([]));

        var services = Build(Answering(Recording), catalogue);

        Assert.Equal(1, (await services.GetRequiredService<EnrichmentService>().CountPendingAsync(Token)).Recordings);

        await EnrichAsync(services);

        Assert.Equal(1, catalogue.RecordingCalls);

        await using (var db = PostgresFixture.CreateContext(_connectionString))
        {
            var recording = await db.Recordings.AsNoTracking().SingleAsync(Token);

            Assert.Equal("classical, orchestral", recording.Genres);
            Assert.Equal("DEF057400010, GBAYE0000001", recording.Isrcs);
            Assert.NotNull(recording.DescribedUtc);
        }

        var again = new StubCatalogue(recording: null, work: null);
        await EnrichAsync(Build(Answering(Recording), again));

        Assert.Equal(0, again.RecordingCalls);
    }

    /// <summary>
    /// No genre is an answer that expires: asked again a week later, never sooner.
    /// </summary>
    [Fact]
    public async Task ARecordingWithNoGenreIsAskedAgainAfterAWeek()
    {
        await SeedLinkedAsync();

        var services = Build(Answering(Recording), Classical());
        await EnrichAsync(services);

        var enrichment = services.GetRequiredService<EnrichmentService>();
        Assert.Equal(0, (await enrichment.CountPendingAsync(Token)).Recordings);

        await using (var db = PostgresFixture.CreateContext(_connectionString))
        {
            Assert.Null((await db.Recordings.AsNoTracking().SingleAsync(Token)).Genres);

            await db.Recordings.ExecuteUpdateAsync(
                update => update.SetProperty(r => r.DescribedUtc, DateTimeOffset.UtcNow.AddDays(-8)),
                Token);
        }

        Assert.Equal(1, (await enrichment.CountPendingAsync(Token)).Recordings);
    }

    /// <summary>A recording or an album that found genres is never asked again, however long ago.</summary>
    [Fact]
    public async Task ARecordingOrAlbumThatFoundGenresIsNeverAskedAgain()
    {
        await SeedLinkedAsync(heldAlbum: true);

        var catalogue = new StubCatalogue(
            recording: RecordingWith([Credit(Mozart, "Wolfgang Amadeus Mozart")], []) with { Genres = ["classical"] },
            work: null)
        { AlbumGenres = ["jazz"] };

        var services = Build(Answering(Recording), catalogue);
        await EnrichAsync(services);

        await using (var db = PostgresFixture.CreateContext(_connectionString))
        {
            var longAgo = DateTimeOffset.UtcNow.AddDays(-30);
            await db.Recordings.ExecuteUpdateAsync(update => update.SetProperty(r => r.DescribedUtc, longAgo), Token);
            await db.ReleaseGroups.ExecuteUpdateAsync(update => update.SetProperty(g => g.GenresLookupUtc, longAgo), Token);
        }

        var pending = await services.GetRequiredService<EnrichmentService>().CountPendingAsync(Token);

        Assert.Equal(0, pending.Recordings);
        Assert.Equal(0, pending.Genres);
    }

    /// <summary>
    /// Each genre the songs carry is asked for its article once: one found is
    /// kept with its link, one with none is stamped, and a second run asks
    /// nothing.
    /// </summary>
    [Fact]
    public async Task EachHeldGenreIsDescribedOnce()
    {
        await SeedLinkedAsync(heldAlbum: true);

        var leads = new Dictionary<string, string> { ["Bebop"] = "Bebop is a style of jazz." };
        var encyclopedia = new StubEncyclopedia { Leads = leads };

        var services = Build(
            Answering(Recording),
            new StubCatalogue(recording: null, work: null) { AlbumGenres = ["bebop"] },
            encyclopedia: encyclopedia);

        await EnrichAsync(services);
        Assert.Equal(0, await PendingGenreDescriptionsAsync(services));
        await EnrichAsync(services);

        Assert.Equal(["Bebop", "Jazz"], encyclopedia.AskedTitles.Order(StringComparer.Ordinal));

        await using (var db = PostgresFixture.CreateContext(_connectionString))
        {
            var described = await db.GenreDescriptions.AsNoTracking().OrderBy(row => row.Genre).ToListAsync(Token);

            Assert.Equal(["Bebop", "Jazz"], described.Select(row => row.Genre));
            Assert.Equal("Bebop is a style of jazz.", described[0].Text);
            Assert.Equal("https://en.wikipedia.org/wiki/Bebop", described[0].Url);
            Assert.Null(described[1].Text);
            Assert.Null(described[1].Url);

            await db.GenreDescriptions
                .Where(row => row.Genre == "Jazz")
                .ExecuteUpdateAsync(update => update.SetProperty(row => row.LookupUtc, DateTimeOffset.UtcNow.AddDays(-8)), Token);
        }

        // A week on, the genre found nothing for is asked again, and its row takes the answer.
        Assert.Equal(1, await PendingGenreDescriptionsAsync(services));
        leads["Jazz"] = "Jazz is a music genre.";
        await EnrichAsync(services);

        await using var after = PostgresFixture.CreateContext(_connectionString);
        var jazz = await after.GenreDescriptions.AsNoTracking().SingleAsync(row => row.Genre == "Jazz", Token);

        Assert.Equal("Jazz is a music genre.", jazz.Text);
        Assert.Equal("https://en.wikipedia.org/wiki/Jazz", jazz.Url);
        Assert.True(jazz.LookupUtc > DateTimeOffset.UtcNow.AddDays(-1));
    }

    private static async Task<int> PendingGenreDescriptionsAsync(IServiceProvider services) =>
        (await services.GetRequiredService<EnrichmentService>().CountPendingAsync(Token)).GenreDescriptions;

    /// <summary>
    /// An album MusicBrainz has no genre for takes a shop's, once MusicBrainz
    /// has been asked; MusicBrainz is still asked weekly, and the shop's stand
    /// until it answers with genres of its own.
    /// </summary>
    [Fact]
    public async Task AnAlbumMusicBrainzHasNoGenreForTakesAShopsUntilMusicBrainzHasOne()
    {
        var group = (await SeedLinkedAsync(heldAlbum: true))!.Value;

        var shops = new StubAlbumGenres(("Symphonies", new AlbumGenresFound(["classical", "orchestral"], "Apple Music", "title")));
        var catalogue = new StubCatalogue(recording: null, work: null);
        var services = Build(Answering(Recording), catalogue, albumGenres: shops);

        await EnrichAsync(services);

        Assert.Equal("Symphonies", Assert.Single(shops.Asked).Title);
        Assert.Equal(("classical, orchestral", "Apple Music"), await GenresOfAsync(group));
        Assert.Equal(0, (await services.GetRequiredService<EnrichmentService>().CountPendingAsync(Token)).ShopGenres);

        await AgeAlbumGenresLookupAsync(group);
        await EnrichAsync(services);

        Assert.Single(shops.Asked);
        Assert.Equal(("classical, orchestral", "Apple Music"), await GenresOfAsync(group));

        await AgeAlbumGenresLookupAsync(group);
        catalogue.AlbumGenres = ["symphony"];
        await EnrichAsync(services);

        Assert.Equal(("symphony", null), await GenresOfAsync(group));
    }

    /// <summary>
    /// An album no shop had a genre for is asked again a week on, and an outage
    /// stamps nothing.
    /// </summary>
    [Fact]
    public async Task AnAlbumNoShopHadAGenreForIsAskedAgainAfterAWeek()
    {
        var group = (await SeedLinkedAsync(heldAlbum: true))!.Value;

        var down = new StubAlbumGenres { Unavailable = true };
        await EnrichAsync(Build(Answering(Recording), new StubCatalogue(null, null), albumGenres: down));

        Assert.Single(down.Asked);

        var shops = new StubAlbumGenres();
        var services = Build(Answering(Recording), new StubCatalogue(null, null), albumGenres: shops);

        Assert.Equal(1, (await services.GetRequiredService<EnrichmentService>().CountPendingAsync(Token)).ShopGenres);

        await EnrichAsync(services);
        await EnrichAsync(services);

        Assert.Single(shops.Asked);
        Assert.Equal((null, null), await GenresOfAsync(group));

        await using (var db = PostgresFixture.CreateContext(_connectionString))
        {
            await db.ReleaseGroups
                .Where(row => row.Id == group)
                .ExecuteUpdateAsync(update => update.SetProperty(row => row.ShopGenresLookupUtc, DateTimeOffset.UtcNow.AddDays(-8)), Token);
        }

        await EnrichAsync(services);

        Assert.Equal(2, shops.Asked.Count);
    }

    /// <summary>
    /// A shop's genres give way once MusicBrainz gives one of the album's
    /// recordings genres, and an album whose recordings have some is never asked.
    /// </summary>
    [Fact]
    public async Task AShopsGenresGiveWayToARecordingsFromMusicBrainz()
    {
        var group = (await SeedLinkedAsync(heldAlbum: true))!.Value;

        await using (var db = PostgresFixture.CreateContext(_connectionString))
        {
            var album = await db.ReleaseGroups.SingleAsync(row => row.Id == group, Token);
            album.Genres = "classical";
            album.GenresSource = "Qobuz";
            album.GenresLookupUtc = DateTimeOffset.UtcNow;
            album.ShopGenresLookupUtc = DateTimeOffset.UtcNow;

            var recording = await db.Recordings.SingleAsync(row => row.Mbid == Recording, Token);
            recording.Genres = "symphony";
            recording.DescribedUtc = DateTimeOffset.UtcNow;

            await db.SaveChangesAsync(Token);
        }

        var shops = new StubAlbumGenres();
        await EnrichAsync(Build(Answering(Recording), new StubCatalogue(null, null), albumGenres: shops));

        Assert.Empty(shops.Asked);
        Assert.Equal((null, null), await GenresOfAsync(group));
    }

    /// <summary>
    /// Only an album with no genre on it or on any recording, once MusicBrainz
    /// has been asked about it, is a question for the shops.
    /// </summary>
    [Fact]
    public async Task OnlyAnAlbumWithNoGenreAnywhereAfterMusicBrainzIsAShopsQuestion()
    {
        var group = (await SeedLinkedAsync(heldAlbum: true))!.Value;
        var enrichment = Build(Answering(Recording), new StubCatalogue(null, null)).GetRequiredService<EnrichmentService>();

        async Task<int> PendingAsync(Action<ReleaseGroup, Recording> set)
        {
            await using (var db = PostgresFixture.CreateContext(_connectionString))
            {
                set(
                    await db.ReleaseGroups.SingleAsync(row => row.Id == group, Token),
                    await db.Recordings.SingleAsync(row => row.Mbid == Recording, Token));

                await db.SaveChangesAsync(Token);
            }

            return (await enrichment.CountPendingAsync(Token)).ShopGenres;
        }

        Assert.Equal(0, await PendingAsync((_, _) => { }));
        Assert.Equal(1, await PendingAsync((album, _) => album.GenresLookupUtc = DateTimeOffset.UtcNow));
        Assert.Equal(0, await PendingAsync((album, _) => album.Genres = "jazz"));
        Assert.Equal(0, await PendingAsync((album, recording) => (album.Genres, recording.Genres) = (null, "jazz")));
    }

    /// <summary>
    /// A person's genres for an album are replaced by no rule: MusicBrainz is
    /// not asked again, the shops are not asked, and its recordings gaining
    /// genres takes nothing off it.
    /// </summary>
    [Theory]
    [InlineData(GenreSources.Person)]
    [InlineData(GenreSources.Agent)]
    public async Task APersonsGenresForAnAlbumAreReplacedByNoRule(string source)
    {
        var group = (await SeedLinkedAsync(heldAlbum: true))!.Value;

        await using (var db = PostgresFixture.CreateContext(_connectionString))
        {
            var album = await db.ReleaseGroups.SingleAsync(row => row.Id == group, Token);
            album.Genres = "blues";
            album.GenresSource = source;
            album.GenresLookupUtc = DateTimeOffset.UtcNow.AddDays(-8);

            var recording = await db.Recordings.SingleAsync(row => row.Mbid == Recording, Token);
            recording.Genres = "jazz";
            recording.DescribedUtc = DateTimeOffset.UtcNow;

            await db.SaveChangesAsync(Token);
        }

        var shops = new StubAlbumGenres();
        var catalogue = new StubCatalogue(null, null) { AlbumGenres = ["rock"] };
        var services = Build(Answering(Recording), catalogue, albumGenres: shops);

        Assert.Equal(0, (await services.GetRequiredService<EnrichmentService>().CountPendingAsync(Token)).Genres);

        await EnrichAsync(services);

        Assert.Empty(shops.Asked);
        Assert.Equal(("blues", source), await GenresOfAsync(group));
    }

    private async Task<(string? Genres, string? Source)> GenresOfAsync(ReleaseGroupId group)
    {
        await using var db = PostgresFixture.CreateContext(_connectionString);
        var row = await db.ReleaseGroups.AsNoTracking().SingleAsync(album => album.Id == group, Token);

        return (row.Genres, row.GenresSource);
    }

    private async Task AgeAlbumGenresLookupAsync(ReleaseGroupId group)
    {
        await using var db = PostgresFixture.CreateContext(_connectionString);

        await db.ReleaseGroups
            .Where(row => row.Id == group)
            .ExecuteUpdateAsync(update => update.SetProperty(row => row.GenresLookupUtc, DateTimeOffset.UtcNow.AddDays(-8)), Token);
    }

    /// <summary>A recording or album no file holds is on neither worklist.</summary>
    [Fact]
    public async Task OnlyHeldRecordingsAndAlbumsAreDescribed()
    {
        await using (var db = PostgresFixture.CreateContext(_connectionString))
        {
            db.Recordings.Add(new Recording { Id = RecordingId.New(), Title = "Unheld", Mbid = Unheld });
            db.ReleaseGroups.Add(new ReleaseGroup
            {
                Id = ReleaseGroupId.New(),
                Title = "Unheld album",
                Mbid = Mb("d1e2f3a4-b5c6-4d7e-8f9a-0b1c2d3e4f5a"),
            });

            await db.SaveChangesAsync(Token);
        }

        var pending = await Build(Answering(Recording), Classical())
            .GetRequiredService<EnrichmentService>()
            .CountPendingAsync(Token);

        Assert.Equal(0, pending.Recordings);
        Assert.Equal(0, pending.Genres);
    }

    /// <summary>The newer stages count towards "is there anything to do", or the button could never reach them.</summary>
    [Fact]
    public void TheNewerStagesAreInTheTotal() =>
        Assert.Equal(75, new EnrichmentPending(0, 0, 0, 0, 0, 0, 0, 0, Recordings: 3, Genres: 4, ParentWorks: 5, Lyrics: 6, Works: 7, Releases: 8, Covers: 9, Classical: 10, GenreDescriptions: 11, ShopGenres: 12).Total);

    /// <summary>
    /// A song is asked about as its held file has it, its words are kept, and
    /// one LRCLIB holds no words for is asked again a week on — and only it.
    /// </summary>
    [Fact]
    public async Task ASongsWordsAreKeptAndOneWithNoneIsAskedAgainAfterAWeek()
    {
        var grace = await SeedSongAsync("Amazing Grace", TimeSpan.FromSeconds(234.4), ("Judy Collins", null));
        var unknown = await SeedSongAsync("Nobody Wrote This Down", TimeSpan.FromSeconds(200), ("Judy Collins", " & "), ("Friends", null));

        var lyrics = new StubLyrics(("Amazing Grace", new SongLyricsFound(34509973, "[00:00.78] Amazing grace", "Amazing grace", false, "album")));
        var services = Build(Answering(Recording), new StubCatalogue(null, null), lyrics: lyrics);

        await EnrichAsync(services);

        Assert.Equal(2, lyrics.Asked.Count);
        Assert.Equal(
            new SongToFind("Amazing Grace", "Judy Collins", null, "Both Sides Now", TimeSpan.FromSeconds(234.4)),
            lyrics.Asked.Single(song => song.Title == "Amazing Grace"));
        Assert.Equal(
            ("Judy Collins & Friends", "Judy Collins"),
            lyrics.Asked.Single(song => song.Title != "Amazing Grace") is var other ? (other.Artist, other.FirstArtist) : default);

        Assert.Equal(1, services.GetRequiredService<EnrichmentService>().LastCompleted!.RecordingsWithLyrics);

        await using (var db = PostgresFixture.CreateContext(_connectionString))
        {
            var words = await db.RecordingLyrics.AsNoTracking().SingleAsync(row => row.RecordingId == grace, Token);
            Assert.Equal("[00:00.78] Amazing grace", words.Synced);
            Assert.Equal("Amazing grace", words.Plain);
            Assert.Equal(34509973, words.LrclibId);
            Assert.Equal("album", words.MatchedBy);

            var none = await db.RecordingLyrics.AsNoTracking().SingleAsync(row => row.RecordingId == unknown, Token);
            Assert.Null(none.Synced);
            Assert.Null(none.Plain);
            Assert.False(none.Instrumental);
        }

        var enrichment = services.GetRequiredService<EnrichmentService>();
        Assert.Equal(0, (await enrichment.CountPendingAsync(Token)).Lyrics);

        await EnrichAsync(services);
        Assert.Equal(2, lyrics.Asked.Count);

        await using (var db = PostgresFixture.CreateContext(_connectionString))
        {
            await db.RecordingLyrics.ExecuteUpdateAsync(
                setters => setters.SetProperty(row => row.SavedUtc, DateTimeOffset.UtcNow.AddDays(-8)),
                Token);
        }

        Assert.Equal(1, (await enrichment.CountPendingAsync(Token)).Lyrics);

        await EnrichAsync(services);
        Assert.Equal(3, lyrics.Asked.Count);
        Assert.Equal("Nobody Wrote This Down", lyrics.Asked[^1].Title);
    }

    /// <summary>
    /// An instrumental is an answer and never asked about again; a busy LRCLIB
    /// stamps nothing, and three songs in a row with no answer end the stage.
    /// </summary>
    [Fact]
    public async Task AnInstrumentalIsAnAnswerAndAnOutageStampsNothing()
    {
        foreach (var title in new[] { "One", "Two", "Three", "Four" })
        {
            await SeedSongAsync(title, TimeSpan.FromSeconds(180), ("Judy Collins", null));
        }

        var busy = new StubLyrics { Unavailable = true };
        var services = Build(Answering(Recording), new StubCatalogue(null, null), lyrics: busy);

        await EnrichAsync(services);

        Assert.Equal(3, busy.Asked.Count);

        await using (var db = PostgresFixture.CreateContext(_connectionString))
        {
            Assert.Empty(await db.RecordingLyrics.AsNoTracking().ToListAsync(Token));
        }

        Assert.Equal(4, (await services.GetRequiredService<EnrichmentService>().CountPendingAsync(Token)).Lyrics);

        var instrumental = new SongLyricsFound(1, null, null, true, "album");
        var answering = new StubLyrics(("One", instrumental), ("Two", instrumental), ("Three", instrumental), ("Four", instrumental));
        var again = Build(Answering(Recording), new StubCatalogue(null, null), lyrics: answering);

        await EnrichAsync(again);

        await using (var db = PostgresFixture.CreateContext(_connectionString))
        {
            await db.RecordingLyrics.ExecuteUpdateAsync(
                setters => setters.SetProperty(row => row.SavedUtc, DateTimeOffset.UtcNow.AddDays(-8)),
                Token);
        }

        Assert.Equal(0, (await again.GetRequiredService<EnrichmentService>().CountPendingAsync(Token)).Lyrics);
    }

    /// <summary>One held song: a recording billed as given, and a file of it on an album, probed at a length.</summary>
    private async Task<RecordingId> SeedSongAsync(string title, TimeSpan length, params (string Name, string? JoinPhrase)[] billed)
    {
        await using var db = PostgresFixture.CreateContext(_connectionString);

        var recording = new Recording { Id = RecordingId.New(), Title = title, Mbid = new Mbid(Guid.CreateVersion7()) };
        var album = new ReleaseGroup { Id = ReleaseGroupId.New(), Title = "Both Sides Now", Mbid = new Mbid(Guid.CreateVersion7()) };

        db.Recordings.Add(recording);
        db.ReleaseGroups.Add(album);

        foreach (var (position, (name, join)) in billed.Index())
        {
            var artist = await db.Artists.FirstOrDefaultAsync(row => row.Name == name, Token)
                ?? db.Artists.Add(new Artist { Id = ArtistId.New(), Name = name, Mbid = new Mbid(Guid.CreateVersion7()) }).Entity;

            db.ArtistCredits.Add(new ArtistCredit
            {
                Id = Guid.CreateVersion7(),
                ArtistId = artist.Id,
                RecordingId = recording.Id,
                Position = position,
                JoinPhrase = join,
            });

            await db.SaveChangesAsync(Token);
        }

        db.MediaFiles.Add(new MediaFile
        {
            Id = MediaFileId.New(),
            Path = $"Judy Collins/Both Sides Now/{title}.flac",
            SizeBytes = 1024,
            LastModifiedUtc = DateTimeOffset.UtcNow,
            RecordingId = recording.Id,
            ReleaseGroupId = album.Id,
            Quality = new AudioQuality
            {
                Codec = "flac",
                SampleRateHz = 44100,
                Channels = 2,
                BitDepth = 16,
                BitrateBps = 900_000,
                IsLossless = true,
                Duration = length,
            },
        });

        await db.SaveChangesAsync(Token);

        return recording.Id;
    }

    /// <summary>Describing a recording again replaces what it said before, rather than adding to it.</summary>
    [Fact]
    public async Task ARecordingDescribedAgainKeepsOnlyItsNewCredits()
    {
        await SeedLinkedAsync();

        await using (var db = PostgresFixture.CreateContext(_connectionString))
        {
            var recording = await db.Recordings.SingleAsync(Token);

            db.Contributions.Add(new Contribution
            {
                Id = Guid.CreateVersion7(),
                RecordingId = recording.Id,
                Type = "producer",
                Name = "Somebody Since Removed",
                Position = 0,
            });

            await db.SaveChangesAsync(Token);
        }

        await EnrichAsync(Build(
            Answering(Recording),
            new StubCatalogue(
                recording: RecordingWith(
                    [Credit(Mozart, "Wolfgang Amadeus Mozart")],
                    [Relation("producer", Karajan, "Michel Glotz", "Person")]),
                work: null)));

        await using var check = PostgresFixture.CreateContext(_connectionString);
        var names = await check.Contributions.AsNoTracking().Select(c => c.Name).ToListAsync(Token);

        Assert.Equal(["Michel Glotz"], names);
    }

    /// <summary>An outage describes nothing and stamps nothing.</summary>
    [Fact]
    public async Task AnOutageLeavesTheRecordingUndescribed()
    {
        await SeedLinkedAsync();

        await EnrichAsync(Build(Answering(Recording), StubCatalogue.Unavailable()));

        await using var db = PostgresFixture.CreateContext(_connectionString);
        Assert.Null((await db.Recordings.AsNoTracking().SingleAsync(Token)).DescribedUtc);
    }

    /// <summary>A movement keeps the work it is a part of, minted from the stub MusicBrainz sends.</summary>
    [Fact]
    public async Task AMovementKeepsTheWorkItIsAPartOf()
    {
        await SeedAsync(("Karajan/Beethoven 5/01 - Allegro.flac", Cluster(1)));

        var whole = Mb("e2c4a6b8-1d3f-4a5b-9c7d-0f2e4a6c8b0d");

        await EnrichAsync(Build(
            Answering(Recording),
            new StubCatalogue(
                recording: RecordingWith([Credit(Mozart, "Wolfgang Amadeus Mozart")], []),
                work: WorkWith([]) with { ParentId = whole, ParentTitle = "Symphony no. 40 in G minor, K. 550" })));

        await using var db = PostgresFixture.CreateContext(_connectionString);

        var parent = await db.Works.AsNoTracking().SingleAsync(w => w.Mbid == whole, Token);
        var movement = await db.Works.AsNoTracking().SingleAsync(w => w.Mbid == WorkId, Token);

        Assert.Equal("Symphony no. 40 in G minor, K. 550", parent.Title);
        Assert.Equal(parent.Id, movement.ParentId);
        Assert.Null(parent.ParentId);
    }

    /// <summary>
    /// A movement nested three deep climbs to the whole piece in one run, and only
    /// the top is asked again a week later.
    /// </summary>
    [Fact]
    public async Task AMovementClimbsToTheWholePieceAndOnlyTheTopIsAskedAgain()
    {
        await SeedAsync(("Ballet Master/Swan Lake/36 - Variation I.flac", Cluster(1)));

        var number = Mb("0b6f4c1e-8a3d-4e2f-9b7c-1d5e3f7a9c01");
        var act = Mb("0b6f4c1e-8a3d-4e2f-9b7c-1d5e3f7a9c02");
        var ballet = Mb("0b6f4c1e-8a3d-4e2f-9b7c-1d5e3f7a9c03");

        MusicBrainzWork Part(Mbid id, string title, Mbid? parent, string? parentTitle) =>
            new(id, title, null, [], parent, parentTitle);

        var catalogue = new StubCatalogue(
            recording: RecordingWith([Credit(Mozart, "Wolfgang Amadeus Mozart")], []),
            work: WorkWith([]) with { ParentId = number, ParentTitle = "Act III, no. 19: Pas de six" },
            works: new Dictionary<Mbid, MusicBrainzWork>
            {
                [number] = Part(number, "Act III, no. 19: Pas de six", act, "Act III"),
                [act] = Part(act, "Act III", ballet, "Swan Lake, op. 20"),
                [ballet] = Part(ballet, "Swan Lake, op. 20", null, null) with { Type = "Ballet", Key = "B minor" },
            });

        var services = Build(Answering(Recording), catalogue);
        await EnrichAsync(services);

        var service = services.GetRequiredService<EnrichmentService>();
        Assert.Equal(0, (await service.CountPendingAsync(Token)).ParentWorks);

        await using (var db = PostgresFixture.CreateContext(_connectionString))
        {
            var rows = await db.Works.AsNoTracking().ToDictionaryAsync(w => w.Mbid!.Value, Token);

            Assert.Equal(rows[number].Id, rows[WorkId].ParentId);
            Assert.Equal(rows[act].Id, rows[number].ParentId);
            Assert.Equal(rows[ballet].Id, rows[act].ParentId);
            Assert.Null(rows[ballet].ParentId);
            Assert.Equal(("Ballet", "B minor"), (rows[ballet].Type, rows[ballet].Key));
            Assert.All([rows[number], rows[act], rows[ballet]], w => Assert.NotNull(w.PartOfLookupUtc));

            // A week on, the top may have gained a parent; the two below it are answered.
            foreach (var row in await db.Works.ToListAsync(Token))
            {
                row.PartOfLookupUtc = row.PartOfLookupUtc?.AddDays(-8);
            }

            await db.SaveChangesAsync(Token);
        }

        Assert.Equal(1, (await service.CountPendingAsync(Token)).ParentWorks);
    }

    /// <summary>
    /// A link's dates are kept as partial as MusicBrainz states them, the
    /// recording's place and performance links beside its people, and the years
    /// a work's composer link states on the work — the whole piece's once the
    /// climb has looked it up, and still no link of the piece's kept as a credit.
    /// </summary>
    [Fact]
    public async Task DatesPlacesAndTheYearsAPieceWasWrittenAreKept()
    {
        await SeedAsync(("Previn/Sleeping Beauty/12 - Scene.flac", Cluster(1)));

        var whole = Mb("e2c4a6b8-1d3f-4a5b-9c7d-0f2e4a6c8b0d");
        var studio = Mb("bd2ad2e0-8ab5-4c11-8b6e-2b9a3b1e1c11");

        var catalogue = new StubCatalogue(
            recording: RecordingWith(
                [Credit(Mozart, "Wolfgang Amadeus Mozart")],
                [Relation("conductor", Karajan, "Herbert von Karajan", "Person") with
                {
                    Begin = new ReleaseDate(1974, 4, 8),
                    End = new ReleaseDate(1974, 4, 9),
                }]) with
            {
                Sessions =
                [
                    new MusicBrainzSession("recorded at", studio, "Abbey Road Studios: Studio 1", new ReleaseDate(1974, 4, 8), new ReleaseDate(1974, 4, 9)),
                    new MusicBrainzSession("performance", WorkId, "Symphony no. 40", new ReleaseDate(1974, 4, null), null),
                ],
            },
            work: WorkWith([Relation("composer", Mozart, "Wolfgang Amadeus Mozart", "Person") with { End = new ReleaseDate(1788, 7, null) }]) with
            {
                ParentId = whole,
                ParentTitle = "Symphony no. 40 in G minor, K. 550",
            },
            works: new Dictionary<Mbid, MusicBrainzWork>
            {
                [whole] = new(
                    whole,
                    "Symphony no. 40 in G minor, K. 550",
                    "Symphony",
                    [Relation("composer", Mozart, "Wolfgang Amadeus Mozart", "Person") with { Begin = new ReleaseDate(1788, null, null), End = new ReleaseDate(1788, 7, 25) }]),
            });

        await EnrichAsync(Build(Answering(Recording), catalogue));

        await using var db = PostgresFixture.CreateContext(_connectionString);

        var conductor = await db.Contributions.AsNoTracking().SingleAsync(c => c.RecordingId != null, Token);
        Assert.Equal("conductor", conductor.Type);
        Assert.Equal(("1974-04-08", "1974-04-09"), (conductor.Begin, conductor.End));

        var sessions = await db.RecordingSessions.AsNoTracking().OrderBy(s => s.Position).ToListAsync(Token);
        Assert.Equal(
            [("recorded at", studio, "Abbey Road Studios: Studio 1", "1974-04-08", "1974-04-09"), ("performance", WorkId, "Symphony no. 40", "1974-04", null)],
            sessions.Select(s => (s.Type, s.Mbid!.Value, s.Name, s.Begin, s.End)));

        var piece = await db.Works.AsNoTracking().SingleAsync(w => w.Mbid == whole, Token);
        Assert.Equal(("1788", "1788-07-25"), (piece.ComposedBegin, piece.ComposedEnd));
        Assert.False(await db.Contributions.AnyAsync(c => c.WorkId == piece.Id, Token));

        var movement = await db.Works.AsNoTracking().SingleAsync(w => w.Mbid == WorkId, Token);
        Assert.Equal((null, "1788-07"), (movement.ComposedBegin, movement.ComposedEnd));
        Assert.Equal("1788-07", (await db.Contributions.AsNoTracking().SingleAsync(c => c.WorkId == movement.Id, Token)).End);
    }

    /// <summary>
    /// An album's genres are asked for once; none found is asked again a week later.
    /// </summary>
    [Fact]
    public async Task AnAlbumsGenresAreKeptAndNoneIsAskedAgainAfterAWeek()
    {
        var album = await SeedLinkedAsync(heldAlbum: true);

        var catalogue = new StubCatalogue(recording: null, work: null) { AlbumGenres = ["blues", "blues rock"] };
        var services = Build(Answering(Recording), catalogue);

        await EnrichAsync(services);

        Assert.Equal(1, catalogue.GenreCalls);

        await using (var db = PostgresFixture.CreateContext(_connectionString))
        {
            var group = await db.ReleaseGroups.AsNoTracking().SingleAsync(g => g.Id == album, Token);
            Assert.Equal("blues, blues rock", group.Genres);
            Assert.NotNull(group.GenresLookupUtc);

            await db.ReleaseGroups.ExecuteUpdateAsync(
                update => update
                    .SetProperty(g => g.Genres, (string?)null)
                    .SetProperty(g => g.GenresLookupUtc, DateTimeOffset.UtcNow.AddDays(-6)),
                Token);
        }

        var enrichment = services.GetRequiredService<EnrichmentService>();
        Assert.Equal(0, (await enrichment.CountPendingAsync(Token)).Genres);

        await using (var db = PostgresFixture.CreateContext(_connectionString))
        {
            await db.ReleaseGroups.ExecuteUpdateAsync(
                update => update.SetProperty(g => g.GenresLookupUtc, DateTimeOffset.UtcNow.AddDays(-8)),
                Token);
        }

        Assert.Equal(1, (await enrichment.CountPendingAsync(Token)).Genres);
    }

    /// <summary>The artist stage keeps every page MusicBrainz links the artist to.</summary>
    [Fact]
    public async Task AnArtistKeepsTheirLinks()
    {
        await SeedAsync(("Karajan/Beethoven 5/01 - Allegro.flac", Cluster(1)));

        var described = new MusicBrainzArtist(
            Karajan, "Herbert von Karajan", "Karajan, Herbert von", "Person", null, "AT", "Male",
            1908, 1989, true, [], [], [],
            [new MusicBrainzLink("discogs", new Uri("https://www.discogs.com/artist/239218"))]);

        await EnrichAsync(Build(
            Answering(Recording),
            new StubCatalogue(
                recording: RecordingWith([Credit(Karajan, "Herbert von Karajan")], []),
                work: null,
                artist: described)));

        await using var db = PostgresFixture.CreateContext(_connectionString);

        var artist = await db.Artists.AsNoTracking().SingleAsync(Token);
        var links = ArtistLinks.Read(artist.LinksJson);

        Assert.Equal(new[] { new ArtistLinks.Entry("discogs", "https://www.discogs.com/artist/239218") }, links);
    }

    /// <summary>
    /// One file already linked to a recording MusicBrainz has not described
    /// since genres were asked for — the shape every enriched library had.
    /// </summary>
    private async Task<ReleaseGroupId?> SeedLinkedAsync(bool heldAlbum = false)
    {
        await using var db = PostgresFixture.CreateContext(_connectionString);

        var recording = new Recording { Id = RecordingId.New(), Title = "Symphony No. 40", Mbid = Recording };
        db.Recordings.Add(recording);

        ReleaseGroup? group = null;

        if (heldAlbum)
        {
            group = new ReleaseGroup
            {
                Id = ReleaseGroupId.New(),
                Title = "Symphonies",
                Mbid = Mb("b1c2d3e4-f5a6-4b7c-8d9e-0f1a2b3c4d5e"),
            };

            db.ReleaseGroups.Add(group);
        }

        db.MediaFiles.Add(new MediaFile
        {
            Id = MediaFileId.New(),
            Path = "Karajan/Beethoven 5/01 - Allegro.flac",
            SizeBytes = 1024,
            LastModifiedUtc = DateTimeOffset.UtcNow,
            AcoustId = Cluster(1),
            AcoustIdCheckedUtc = DateTimeOffset.UtcNow,
            AcoustIdOutcome = AcoustIdOutcome.Identified,
            RecordingId = recording.Id,
            RecordingLookupUtc = DateTimeOffset.UtcNow,
            EnrichmentOutcome = EnrichmentOutcome.Linked,
            ReleaseGroupId = group?.Id,
        });

        await db.SaveChangesAsync(Token);
        return group?.Id;
    }

    private static async Task EnrichAsync(ServiceProvider services)
    {
        var enrichment = services.GetRequiredService<EnrichmentService>();

        Assert.Equal(EnrichmentStatus.Started, enrichment.Start().Status);

        var deadline = DateTimeOffset.UtcNow.AddMinutes(2);

        while (enrichment.IsRunning && DateTimeOffset.UtcNow < deadline)
        {
            await Task.Delay(25, Token);
        }

        Assert.False(enrichment.IsRunning, "The enrichment pass did not finish.");
    }

    /// <summary>
    /// One catalogue row per file, as identification would have left it.
    /// </summary>
    /// <param name="fingerprinted">
    /// Whether the row carries a stored fingerprint. False models the file
    /// identification adopted straight from an existing tag, which never
    /// fingerprints.
    /// </param>
    private async Task SeedAsync(
        bool fingerprinted,
        params (string Path, AcoustId Cluster)[] files)
    {
        await using var db = PostgresFixture.CreateContext(_connectionString);

        foreach (var (path, cluster) in files)
        {
            db.MediaFiles.Add(new MediaFile
            {
                Id = MediaFileId.New(),
                Path = path,
                SizeBytes = 1024,
                LastModifiedUtc = DateTimeOffset.UtcNow,
                AcoustId = cluster,
                AcoustIdCheckedUtc = DateTimeOffset.UtcNow,
                AcoustIdOutcome = AcoustIdOutcome.Identified,

                // The fingerprint carries the cluster, so the stub lookup can
                // answer per cluster from the one argument it is given. Real
                // fingerprints work the same way — the same audio produces the
                // same string — which is what makes the memo sound.
                Fingerprint = fingerprinted ? FingerprintFor(cluster) : null,
                FingerprintDuration = fingerprinted ? TimeSpan.FromMinutes(7) : null,
            });
        }

        await db.SaveChangesAsync(Token);
    }

    private Task SeedAsync(params (string Path, AcoustId Cluster)[] files) =>
        SeedAsync(fingerprinted: true, files);

    private static string FingerprintFor(AcoustId cluster) => $"AQAA-{cluster.Value:N}";

    private static AcoustId Cluster(int n) =>
        new(new Guid($"11111111-2222-4333-8444-{n:D12}"));

    private static Mbid Mb(string value) => new(Guid.Parse(value));

    /// <summary>A lookup that names the same recording whatever it is asked.</summary>
    private static StubLookup Answering(Mbid recording) => new(_ => recording);

    /// <summary>
    /// The classical shape: billed to the composer, everyone who played it in
    /// relationships, and a soloist who must not become an artist.
    /// </summary>
    private static StubCatalogue Classical(IReadOnlyDictionary<Mbid, Mbid>? merged = null) =>
        new(
            merged: merged,
            recording: RecordingWith(
                credits: [Credit(Mozart, "Wolfgang Amadeus Mozart")],
                relations:
                [
                    Relation("conductor", Karajan, "Herbert von Karajan", "Person"),
                    Relation("performing orchestra", Berliner, "Berliner Philharmoniker", "Group"),
                    Relation("instrument", Soloist, "Anne-Sophie Mutter", "Person"),
                ]),
            work: WorkWith([Relation("composer", Mozart, "Wolfgang Amadeus Mozart", "Person")]));

    private static StubCatalogue Collaboration() =>
        new(
            recording: new MusicBrainzRecording(
                Recording, "Nutbush City Limits", null, TimeSpan.FromMinutes(4),
                [Credit(Karajan, "Beth Hart", " & "), Credit(Berliner, "Joe Bonamassa")],
                [], [], [], null, null),
            work: null);

    private static MusicBrainzRecording RecordingWith(
        IReadOnlyList<MusicBrainzCredit> credits,
        IReadOnlyList<MusicBrainzRelation> relations) =>
        new(
            Recording,
            "Symphony No. 40 in G minor, K. 550: I. Molto allegro",
            null,
            TimeSpan.FromMinutes(7),
            credits,
            [],
            [],
            relations,
            WorkId,
            "Symphony no. 40 in G minor, K. 550");

    private static MusicBrainzWork WorkWith(IReadOnlyList<MusicBrainzRelation> relations) =>
        new(WorkId, "Symphony no. 40 in G minor, K. 550", "Symphony", relations);

    private static MusicBrainzCredit Credit(Mbid artist, string name, string? joinPhrase = null) =>
        new(artist, name, $"{name} (sort)", joinPhrase, null, "Person");

    private static MusicBrainzRelation Relation(
        string type,
        Mbid artist,
        string name,
        string? artistType) =>
        new(type, null, artist, name, $"{name} (sort)", artistType, null);

    /// <summary>The same graph Program builds for this pass, minus the web host.</summary>
    private ServiceProvider Build(
        IAcoustIdLookup lookup,
        IMusicBrainzCatalogue catalogue,
        IArtistPortraits? portraits = null,
        IArtistPortraits? pressPhotos = null,
        IArtistPortraits? thumbnails = null,
        IReleaseDiscovery? releases = null,
        IEncyclopedia? encyclopedia = null,
        IArtistBanners? banners = null,
        IAlbumMotions? motions = null,
        IAlbumBooklets? booklets = null,
        ISongLyrics? lyrics = null,
        ICoverArtArchive? archive = null,
        IClassicalAlbums? classical = null,
        IAlbumGenres? albumGenres = null)
    {
        var services = new ServiceCollection();

        services.AddLogging();
        services.AddSignalR();
        services.AddDbContext<FonotecaDbContext>(options => options.UseNpgsql(_connectionString));

        services.AddSingleton<IClock, SystemClock>();
        services.AddSingleton(lookup);
        services.AddSingleton(catalogue);

        // Finds nothing unless a test says otherwise, which is a real answer and
        // the commonest one — most of a library has no photograph anywhere. One
        // keyed registration per source, because the pass asks them in a stated
        // order and has to be able to say which it wants.
        services.AddKeyedSingleton<IArtistPortraits>(
            ArtistPortraitSources.Wikidata,
            portraits ?? new StubPortraits());

        services.AddKeyedSingleton<IArtistPortraits>(
            ArtistPortraitSources.Qobuz,
            pressPhotos ?? new StubPortraits());

        // The third source is registered and finds nothing unless a test asks
        // for it, so the existing Qobuz-versus-Wikidata expectations are
        // unchanged by its arrival — which is the point: a source that answers
        // for nobody must not alter what the others decide.
        services.AddKeyedSingleton<IArtistPortraits>(
            ArtistPortraitSources.AudioDb,
            thumbnails ?? new StubPortraits());

        // Finds nothing unless a test says otherwise, which is the commonest real
        // answer: a shop carries records by the artists it sells, and most of a
        // followed list is not on any one of them. Registered whatever the test
        // is about, because `EnrichmentService` now resolves it at construction —
        // without this every test in this file fails on the container rather
        // than on its own subject.
        services.AddKeyedSingleton<IReleaseDiscovery>(
            ReleaseDiscoverySources.Qobuz,
            releases ?? new StubDiscovery());

        // Find nothing unless a test says otherwise, like the pictures.
        services.AddSingleton(encyclopedia ?? new StubEncyclopedia());
        services.AddSingleton(banners ?? new StubBanners());
        services.AddSingleton(motions ?? new StubMotions());
        services.AddSingleton(classical ?? new StubClassical());
        services.AddSingleton(booklets ?? new StubBooklets());
        services.AddSingleton(albumGenres ?? new StubAlbumGenres());
        services.AddSingleton(lyrics ?? new StubLyrics());
        services.AddSingleton(archive ?? new StubArchive());

        // Unconfigured, so the shop answers nothing without being asked.
        services.AddHttpClient();
        services.AddSingleton<QobuzClient>();
        services.AddSingleton<QobuzCovers>();

        services.Configure<WikidataOptions>(options => options.BatchSize = 2);
        services.AddSingleton<LibraryWorkGate>();
        services.AddSingleton<EnrichmentService>();
        services.AddSingleton<IHostApplicationLifetime, NeverStops>();

        var provider = services.BuildServiceProvider();
        _providers.Add(provider);
        return provider;
    }

    /// <summary>
    /// Answers pictures for the artists it was told about, and counts the asking.
    /// </summary>
    /// <remarks>
    /// The count is the point in two of the tests below: one asserts that an
    /// artist with no picture is never asked about twice, and the other that a
    /// batch which failed is not immediately re-claimed — a loop whose claim
    /// query is keyed on a stamp that the failure did not write.
    /// </remarks>
    private sealed class StubPortraits(params (Mbid Artist, string Image)[] pictures)
        : IArtistPortraits
    {
        private readonly Dictionary<Mbid, Uri> _pictures =
            pictures.ToDictionary(row => row.Artist, row => new Uri(row.Image));

        private int _calls;

        public int Calls => Volatile.Read(ref _calls);

        /// <summary>When set, every batch fails the way an outage does.</summary>
        public bool Unavailable { get; init; }

        /// <summary>Every artist this stub was asked about, in order.</summary>
        public List<ArtistToPicture> Asked { get; } = [];

        public Task<IReadOnlyDictionary<Mbid, Uri>> FindAsync(
            IReadOnlyCollection<ArtistToPicture> artists,
            CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _calls);

            lock (Asked) Asked.AddRange(artists);

            if (Unavailable)
            {
                throw new ProviderUnavailableException("stub", "the service is down.");
            }

            IReadOnlyDictionary<Mbid, Uri> found = artists
                .Select(artist => artist.Id)
                .Where(_pictures.ContainsKey)
                .Distinct()
                .ToDictionary(artist => artist, artist => _pictures[artist]);

            return Task.FromResult(found);
        }
    }

    /// <summary>
    /// A shop that carries whatever a test says it carries.
    /// </summary>
    /// <remarks>
    /// Finds nothing by default, which is both the commonest real answer and
    /// what keeps every existing test in this file unchanged by the discovery
    /// stage's arrival — the same bargain the third picture source took.
    ///
    /// The call count matters for the same reason it does on
    /// <see cref="StubPortraits"/>: a source asked twice about one artist in a
    /// single run is a worklist that does not converge.
    /// </remarks>
    /// <summary>Answers articles for the ids it was told about, and records the asking.</summary>
    private sealed class StubEncyclopedia(params (Mbid Id, string Text)[] articles) : IEncyclopedia
    {
        public bool Unavailable { get; init; }

        public List<Mbid> Asked { get; } = [];

        public Task<IReadOnlyDictionary<Mbid, Article>> ArtistsAsync(
            IReadOnlyCollection<Mbid> artists,
            CancellationToken cancellationToken = default) => Answer(artists);

        public Task<IReadOnlyDictionary<Mbid, Article>> ReleaseGroupsAsync(
            IReadOnlyCollection<Mbid> groups,
            CancellationToken cancellationToken = default) => Answer(groups);

        /// <summary>Article leads by title, for the genres.</summary>
        public IReadOnlyDictionary<string, string> Leads { get; init; } = new Dictionary<string, string>();

        public List<string> AskedTitles { get; } = [];

        public Task<IReadOnlyDictionary<string, Article>> LeadsAsync(
            IReadOnlyCollection<string> titles,
            CancellationToken cancellationToken = default)
        {
            lock (AskedTitles) AskedTitles.AddRange(titles);

            if (Unavailable) throw new ProviderUnavailableException("stub", "Wikipedia is down.");

            IReadOnlyDictionary<string, Article> found = titles
                .Where(Leads.ContainsKey)
                .ToDictionary(
                    title => title,
                    title => new Article(Leads[title], new Uri($"https://en.wikipedia.org/wiki/{Uri.EscapeDataString(title)}")));

            return Task.FromResult(found);
        }

        private Task<IReadOnlyDictionary<Mbid, Article>> Answer(IReadOnlyCollection<Mbid> ids)
        {
            lock (Asked) Asked.AddRange(ids);

            if (Unavailable) throw new ProviderUnavailableException("stub", "Wikipedia is down.");

            IReadOnlyDictionary<Mbid, Article> found = articles
                .Where(article => ids.Contains(article.Id))
                .ToDictionary(
                    article => article.Id,
                    article => new Article(article.Text, new Uri($"https://en.wikipedia.org/wiki/{article.Id.Value:N}")));

            return Task.FromResult(found);
        }
    }

    /// <summary>Answers motion artwork for the barcodes it was told about, and records the asking.</summary>
    private sealed class StubMotions(params (string Barcode, AlbumMotionFound Found)[] videos) : IAlbumMotions
    {
        public bool Unavailable { get; init; }

        public List<AlbumToFind> Asked { get; } = [];

        public Task<AlbumMotionFound?> FindAsync(AlbumToFind album, CancellationToken cancellationToken = default)
        {
            lock (Asked) Asked.Add(album);

            if (Unavailable) throw new ProviderUnavailableException("stub", "Apple Music is down.");

            return Task.FromResult(videos.FirstOrDefault(video => video.Barcode == album.Barcode).Found);
        }
    }

    /// <summary>Answers genres for the album titles it was told about, and records the asking.</summary>
    private sealed class StubAlbumGenres(params (string Title, AlbumGenresFound Found)[] albums) : IAlbumGenres
    {
        public bool Unavailable { get; init; }

        public List<AlbumToFind> Asked { get; } = [];

        public Task<AlbumGenresFound?> FindAsync(AlbumToFind album, CancellationToken cancellationToken = default)
        {
            lock (Asked) Asked.Add(album);

            if (Unavailable) throw new ProviderUnavailableException("stub", "The shops are down.");

            return Task.FromResult(albums.FirstOrDefault(entry => entry.Title == album.Title).Found);
        }
    }

    /// <summary>Answers words for the titles it was told about, and records the asking.</summary>
    private sealed class StubLyrics(params (string Title, SongLyricsFound Found)[] songs) : ISongLyrics
    {
        public bool Unavailable { get; init; }

        public List<SongToFind> Asked { get; } = [];

        public Task<SongLyricsFound?> FindAsync(SongToFind song, CancellationToken cancellationToken = default)
        {
            lock (Asked) Asked.Add(song);

            if (Unavailable) throw new ProviderUnavailableException("stub", "LRCLIB is busy.");

            return Task.FromResult<SongLyricsFound?>(songs.FirstOrDefault(entry => entry.Title == song.Title).Found);
        }
    }

    /// <summary>Answers a booklet where an album's editions include the one it was told about.</summary>
    private sealed class StubBooklets(params (Mbid Edition, AlbumBookletFound Found)[] booklets) : IAlbumBooklets
    {
        public bool Unavailable { get; init; }

        /// <summary>Editions whose album cannot be answered, as one on a dead archive.org node.</summary>
        public IReadOnlySet<Mbid> UnavailableFor { get; init; } = new HashSet<Mbid>();

        public List<(AlbumToFind Album, IReadOnlyList<Mbid> Editions)> Asked { get; } = [];

        public Task<AlbumBookletFound> FindAsync(
            AlbumToFind album,
            IReadOnlyList<Mbid> editions,
            CancellationToken cancellationToken = default)
        {
            lock (Asked) Asked.Add((album, editions));

            if (Unavailable || editions.Any(UnavailableFor.Contains))
            {
                throw new ProviderUnavailableException("stub", "The archive is down.");
            }

            return Task.FromResult(
                booklets.FirstOrDefault(booklet => editions.Contains(booklet.Edition)).Found ?? AlbumBookletFound.None);
        }
    }

    /// <summary>Answers banners for the artists it was told about, and records the asking.</summary>
    private sealed class StubBanners(params (Mbid Id, string Url)[] banners) : IArtistBanners
    {
        public List<Mbid> Asked { get; } = [];

        public Task<IReadOnlyDictionary<Mbid, Uri>> FindAsync(
            IReadOnlyCollection<Mbid> artists,
            CancellationToken cancellationToken = default)
        {
            lock (Asked) Asked.AddRange(artists);

            IReadOnlyDictionary<Mbid, Uri> found = banners
                .Where(banner => artists.Contains(banner.Id))
                .ToDictionary(banner => banner.Id, banner => new Uri(banner.Url));

            return Task.FromResult(found);
        }
    }

    private sealed class StubDiscovery(params DiscoveredRelease[] releases) : IReleaseDiscovery
    {
        private int _calls;

        public int Calls => Volatile.Read(ref _calls);

        /// <summary>When set, every request fails the way an outage does.</summary>
        public bool Unavailable { get; init; }

        /// <summary>
        /// When set, every request fails the way an expired credential does.
        /// </summary>
        /// <remarks>
        /// A separate flag because the two are different exception types and the
        /// pass treated them differently: an outage was caught and a refusal was
        /// not, so a stale Qobuz token aborted the run and took the artist's
        /// MusicBrainz answer with it. Nothing modelled that until this existed.
        /// </remarks>
        public bool Rejected { get; init; }

        /// <summary>Every artist this stub was asked about, in order.</summary>
        public List<ArtistToPicture> Asked { get; } = [];

        public Task<DiscoveredReleases> FindAsync(
            ArtistToPicture artist,
            CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _calls);

            lock (Asked) Asked.Add(artist);

            if (Unavailable)
            {
                throw new ProviderUnavailableException("stub", "the shop is down.");
            }

            if (Rejected)
            {
                throw new ProviderRejectedException("stub", "the token has expired.");
            }

            return Task.FromResult(new DiscoveredReleases(releases, releases.Length));
        }
    }

    /// <summary>
    /// Answers one recording MBID per cluster, and counts the asking.
    /// </summary>
    /// <remarks>
    /// The cluster is recovered from the fingerprint, which is how the real
    /// service works: the argument identifies the audio, and the audio is what
    /// determines the cluster. That keeps the memo under test rather than
    /// papered over — a stub answering from a call counter would pass whether or
    /// not the pass ever asked twice about the same cluster.
    /// </remarks>
    private sealed class StubLookup(Func<AcoustId, Mbid?> answer) : IAcoustIdLookup
    {
        private int _calls;

        public int Calls => Volatile.Read(ref _calls);

        public Task<IReadOnlyList<AcoustIdMatch>> LookupAsync(
            AudioFingerprint fingerprint,
            CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _calls);

            var cluster = new AcoustId(Guid.Parse(fingerprint.Value["AQAA-".Length..]));
            var recording = answer(cluster);

            IReadOnlyList<AcoustIdMatch> matches = recording is { } id
                ? [new AcoustIdMatch(cluster.Value, 0.97, [new AcoustIdRecordingRef(id, 40)])]
                : [new AcoustIdMatch(cluster.Value, 0.97, [])];

            return Task.FromResult(matches);
        }
    }

    /// <summary>
    /// Answers a recording for whatever id it is asked, and counts each kind of ask.
    /// </summary>
    /// <remarks>
    /// The id is echoed into the answer rather than fixed, so two clusters
    /// naming two recordings really do produce two rows — which is what makes
    /// the work memo's test mean anything.
    /// </remarks>
    private sealed class StubCatalogue(
        MusicBrainzRecording? recording,
        MusicBrainzWork? work,
        bool unavailable = false,
        MusicBrainzArtist? artist = null,
        Func<IReadOnlyList<MusicBrainzReleaseGroup>>? discography = null,
        IReadOnlyDictionary<Mbid, Mbid>? merged = null,
        IReadOnlyDictionary<Mbid, MusicBrainzWork>? works = null,
        IReadOnlyDictionary<Mbid, MusicBrainzRelease>? releases = null) : IMusicBrainzCatalogue
    {
        private readonly List<Mbid> _releasesAsked = [];
        private int _recordingCalls;
        private int _workCalls;
        private int _artistCalls;
        private int _browseCalls;
        private int _genreCalls;

        public int RecordingCalls => Volatile.Read(ref _recordingCalls);

        public int WorkCalls => Volatile.Read(ref _workCalls);

        public int ArtistCalls => Volatile.Read(ref _artistCalls);

        public int BrowseCalls => Volatile.Read(ref _browseCalls);

        public int GenreCalls => Volatile.Read(ref _genreCalls);

        /// <summary>What every album's genres come back as; empty is "nobody has voted".</summary>
        public IReadOnlyList<string> AlbumGenres { get; set; } = [];

        /// <summary>False models a mirror mid-replication, whose browse ends short.</summary>
        public bool BrowseComplete { get; set; } = true;

        public static StubCatalogue Unavailable() => new(null, null, unavailable: true);

        /// <summary>Never searched for. Only the by-hand album screen searches.</summary>
        public Task<IReadOnlyList<MusicBrainzReleaseMatch>> SearchReleasesAsync(
            string query,
            int limit,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<MusicBrainzReleaseMatch>>([]);

        public Task<IReadOnlyList<MusicBrainzReleaseGroupMatch>> SearchReleaseGroupsAsync(
            string query,
            int limit,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<MusicBrainzReleaseGroupMatch>>([]);

        public Task<IReadOnlyList<MusicBrainzReleaseCandidate>> BrowseReleasesForReleaseGroupAsync(
            Mbid releaseGroup,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<MusicBrainzReleaseCandidate>>([]);

        public Task<MusicBrainzRecording?> GetRecordingAsync(
            Mbid id,
            CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _recordingCalls);

            if (unavailable) throw new ProviderUnavailableException("MusicBrainz", "Stubbed outage.");

            // A merged MBID is answered under the recording it became, as WS/2's
            // redirect delivers it; anything else echoes the id asked for.
            return Task.FromResult(recording is null
                ? null
                : recording with { Id = merged?.GetValueOrDefault(id, id) ?? id });
        }

        /// <summary>Every release asked for, in order.</summary>
        public IReadOnlyList<Mbid> ReleasesAsked
        {
            get
            {
                lock (_releasesAsked) return [.. _releasesAsked];
            }
        }

        /// <summary>True models an outage on the work and release lookups alone.</summary>
        public bool DescriptionsUnavailable { get; set; }

        /// <summary>The release where <c>releases</c> names it, else null: MusicBrainz no longer knows it.</summary>
        public Task<MusicBrainzRelease?> GetReleaseAsync(
            Mbid id,
            CancellationToken cancellationToken = default)
        {
            if (releases is null)
            {
                throw new InvalidOperationException(
                    "Enrichment does not attribute releases; nothing here should call this.");
            }

            lock (_releasesAsked) _releasesAsked.Add(id);

            if (DescriptionsUnavailable) throw new ProviderUnavailableException("MusicBrainz", "Stubbed outage.");

            return Task.FromResult(releases.TryGetValue(id, out var named) ? named : null);
        }

        /// <summary>
        /// What MusicBrainz says a followed artist released.
        /// </summary>
        /// <remarks>
        /// Empty rather than throwing like its neighbours, because enrichment
        /// genuinely calls this one: the discography stage browses a followed
        /// artist's release groups. Most fixtures here follow nobody, so the
        /// stage's worklist is empty and this is never reached — but throwing
        /// would turn the day somebody adds a followed artist into a failure in
        /// an unrelated test rather than into the thing they were testing.
        ///
        /// A <see cref="Func{TResult}"/> rather than a list, because the whole
        /// point of monitoring is the difference between two browses of the same
        /// artist: the first is a baseline and the second is what turned up
        /// since. A fixed list cannot express that, and a stub that cannot
        /// change its answer can only test half the rule.
        /// </remarks>
        public Task<MusicBrainzDiscography> BrowseReleaseGroupsForArtistAsync(
            Mbid artist,
            CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _browseCalls);

            if (unavailable) throw new ProviderUnavailableException("MusicBrainz", "Stubbed outage.");

            return Task.FromResult(new MusicBrainzDiscography(discography?.Invoke() ?? [], BrowseComplete));
        }

        public Task<IReadOnlyList<MusicBrainzReleaseCandidate>> BrowseReleasesForRecordingAsync(
            Mbid recording,
            CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException(
                "Enrichment does not attribute releases; nothing here should call this.");

        public Task<IReadOnlyList<Mbid>> RecordingsForIsrcAsync(string isrc, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<Mbid>>([]);

        public Task<IReadOnlyList<string>?> GetReleaseGroupGenresAsync(Mbid id, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _genreCalls);

            if (unavailable) throw new ProviderUnavailableException("MusicBrainz", "Stubbed outage.");

            return Task.FromResult<IReadOnlyList<string>?>(AlbumGenres);
        }

        /// <summary>The work asked for where <c>works</c> names it, else the one work every lookup answers.</summary>
        public Task<MusicBrainzWork?> GetWorkAsync(Mbid id, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _workCalls);

            if (DescriptionsUnavailable) throw new ProviderUnavailableException("MusicBrainz", "Stubbed outage.");

            return Task.FromResult(works is not null && works.TryGetValue(id, out var named) ? named : work);
        }

        /// <summary>
        /// Echoes the id into the answer, like <see cref="GetRecordingAsync"/>.
        /// </summary>
        /// <remarks>
        /// The outage applies here too, and it has to: the artist stage's whole
        /// bargain is that a transient failure leaves <c>LookupUtc</c> null so
        /// the next run retries, and a stub that answered through an outage
        /// could not test it.
        /// </remarks>
        public Task<MusicBrainzArtist?> GetArtistAsync(
            Mbid id,
            CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _artistCalls);

            if (unavailable) throw new ProviderUnavailableException("MusicBrainz", "Stubbed outage.");

            return Task.FromResult(artist is null ? null : artist with { Id = merged?.GetValueOrDefault(id, id) ?? id });
        }
    }

    /// <summary>Never stops, because these tests own the lifetime themselves.</summary>
    private sealed class NeverStops : IHostApplicationLifetime
    {
        public CancellationToken ApplicationStarted => CancellationToken.None;

        public CancellationToken ApplicationStopping => CancellationToken.None;

        public CancellationToken ApplicationStopped => CancellationToken.None;

        public void StopApplication()
        {
        }
    }
}
