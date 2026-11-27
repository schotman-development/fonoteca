using System.Diagnostics;
using System.Text.Json;
using Fonoteca.Api.Configuration;
using Fonoteca.Api.Endpoints;
using Fonoteca.Api.Logging;
using Fonoteca.Api.Matching;
using Fonoteca.Api.Realtime;
using Fonoteca.Data;
using Fonoteca.Domain.Abstractions;
using Fonoteca.Domain.Acquisition;
using Fonoteca.Domain.Catalogue;
using Fonoteca.Domain.Events;
using Fonoteca.Domain.Identification;
using Fonoteca.Providers.AppleMusic;
using Fonoteca.Providers.AudioDb;
using Fonoteca.Providers.Qobuz;
using Fonoteca.Providers.Wikidata;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Fonoteca.Api.Library;

/// <summary>
/// Turns identified files into a catalogue: recordings, works and the artists behind them.
/// </summary>
/// <remarks>
/// Identification answers "what audio is this" and stops there. It decides an
/// AcoustID cluster, writes it into the file's tags, and discards the MusicBrainz
/// recording MBIDs it looked at on the way past — which is why a fully identified
/// library still has zero artists and nothing to browse. This pass is the other
/// half: cluster to recording, recording to metadata, metadata to rows.
///
/// <b>It opens no files.</b> The fingerprints are already in the catalogue, so
/// the AcoustID lookup is a database read and an HTTP request, with no decoding
/// and no disk. That matters more than it sounds: it means this pass can run
/// against a library whose volume is unmounted, and that re-asking after a rule
/// change costs turns at the rate limit rather than hours of fpcalc.
///
/// <b>Sequential, and deliberately not a pipeline.</b> The identification pass
/// splits into two stages because its halves have different costs — local CPU
/// against a remote rate limit — and pays for a bounded channel and the
/// deadlock hazard that comes with it. Here both halves are gated network calls:
/// AcoustID at 340ms and MusicBrainz at whatever the server earns. Running them
/// concurrently buys nothing at all, because <c>RequestGate</c> would serialise
/// them again one layer down, so a plain loop is both simpler and exactly as
/// fast. No producer, no consumer, nothing to deadlock.
///
/// <b>Three memoisations, all within one run</b>, and each pays for a different
/// repetition:
///
/// <list type="bullet">
/// <item>By AcoustID cluster, so the five encodings of one track that
/// identification found separately cost one lookup between them.</item>
/// <item>By recording MBID, because those five files are one recording and
/// asking MusicBrainz five times would be five identical answers.</item>
/// <item>By work MBID, which is the big one on a classical library: a symphony
/// is four movements across a dozen recordings and one work.</item>
/// </list>
///
/// Durability is the catalogue, as in the identification pass: the worklist is a
/// query, each file is committed as it resolves, and a process killed at any
/// moment leaves work the next run picks up. Hence one scope and one
/// <c>SaveChanges</c> per file rather than a batch.
/// </remarks>
public sealed class EnrichmentService(
    LibraryWorkGate gate,
    IServiceScopeFactory scopeFactory,
    IAcoustIdLookup acoustId,
    IMusicBrainzCatalogue musicBrainz,
    [FromKeyedServices(ArtistPortraitSources.Wikidata)] IArtistPortraits portraits,
    [FromKeyedServices(ArtistPortraitSources.Qobuz)] IArtistPortraits pressPhotos,
    [FromKeyedServices(ArtistPortraitSources.AudioDb)] IArtistPortraits audioDbPhotos,
    [FromKeyedServices(ReleaseDiscoverySources.Qobuz)] IReleaseDiscovery qobuzReleases,
    IEncyclopedia encyclopedia,
    IArtistBanners banners,
    IAlbumMotions motions,
    IClassicalAlbums classical,
    IAlbumBooklets booklets,
    IAlbumGenres albumGenres,
    ICoverArtArchive archive,
    QobuzCovers shopCovers,
    ISongLyrics lyrics,
    IOptions<WikidataOptions> portraitOptions,
    IOptions<FonotecaOptions> options,
    IHubContext<JobsHub, IJobsClient> hub,
    IHostApplicationLifetime lifetime,
    IClock clock,
    ILogger<EnrichmentService> logger) : IHostedService, IDisposable
{
    /// <summary>The kind this pass takes the gate as, and the job kind on the wire.</summary>
    public const string JobKind = "library.enrich";

    /// <summary>Rows claimed per query. Bounded so a cancelled pass stops promptly.</summary>
    private const int PageSize = 500;

    /// <summary>
    /// The widest <c>Artists.Genres</c> the column can hold.
    /// </summary>
    /// <remarks>
    /// <b>A clamp on the string, because the column's limit is on the string.</b>
    /// This was a cap on the <i>count</i> first, which is not the same bound:
    /// twelve genres is about 560 characters in practice and would not have
    /// tripped, but "in practice" is not what a <c>varchar(1000)</c> checks. A
    /// write that overruns throws out of <c>SaveChangesAsync</c>, the backstop
    /// rolls back the stamp with it, and the row is then re-asked about on every
    /// run forever, spending a turn at the rate limit each time to fail
    /// identically — which is precisely the failure the bound exists to prevent.
    /// </remarks>
    private const int MaxGenresLength = 1000;

    /// <summary>
    /// Genres kept per artist, most-voted first.
    /// </summary>
    /// <remarks>
    /// Four times what any screen prints, and the mapper has already ordered
    /// them by votes — so the ones dropped are the ones somebody would argue
    /// with. Unlike <see cref="MaxGenresLength"/> this one is a preference, and
    /// it is what keeps the clamp below from ever having anything to do.
    /// </remarks>
    internal const int MaxGenres = 12;

    /// <summary>How often progress reaches the browser. Not per file.</summary>
    private static readonly TimeSpan ProgressInterval = TimeSpan.FromMilliseconds(250);

    private readonly SemaphoreSlim _finished = new(0, 1);

    private CancellationTokenSource? _cancellation;
    private volatile EnrichmentProgress? _progress;
    private volatile EnrichmentSummary? _lastCompleted;

    private volatile string? _lastError;

    /// <summary>Why the last run stopped early; null when it did not.</summary>
    public string? LastError => _lastError;

    public bool IsRunning => _progress is not null;

    /// <summary>Where the running pass has got to, or null when nothing is running.</summary>
    public EnrichmentProgress? Progress => _progress;

    /// <summary>
    /// The last pass that finished since startup.
    /// </summary>
    /// <remarks>In memory, like the scan's and the identification pass's.</remarks>
    public EnrichmentSummary? LastCompleted => _lastCompleted;

    /// <summary>
    /// What is left to ask about, split by what kind of question it is.
    /// </summary>
    /// <remarks>
    /// <b>Two numbers rather than one, and that is the artist stage leaking into
    /// an existing screen.</b> It used to be "identified files nobody has asked
    /// about yet", and `EnrichmentPanel` prints it in those words — so the
    /// moment artists joined the total, a library whose files are all enriched
    /// rendered "2,838 identified files with no recording yet", which is false
    /// in both nouns. Summing them here and letting the caller word it would
    /// only move the lie.
    ///
    /// <see cref="EnrichmentPending.Total"/> is what the button's "anything to
    /// do?" test reads, and is the sum, so the enable rule did not change.
    /// </remarks>
    public async Task<EnrichmentPending> CountPendingAsync(
        CancellationToken cancellationToken = default)
    {
        var scope = scopeFactory.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            var db = scope.ServiceProvider.GetRequiredService<FonotecaDbContext>();

            var unasked = await db.MediaFiles
                .Where(f => f.AcoustId != null
                    && f.RecordingLookupUtc == null
                    && f.IdentityDecidedUtc == null)
                .CountAsync(cancellationToken)
                .ConfigureAwait(false);

            var personFiled = await db.MediaFiles
                .Where(PersonFiled)
                .CountAsync(cancellationToken)
                .ConfigureAwait(false);

            var recordings = await db.Recordings
                .Where(UndescribedRecording(NothingFoundCutoff))
                .CountAsync(cancellationToken)
                .ConfigureAwait(false);

            var genres = await db.ReleaseGroups
                .Where(UngenredAlbum(NothingFoundCutoff))
                .CountAsync(cancellationToken)
                .ConfigureAwait(false);

            var parentWorks = await UnclimbedWorks(db, NothingFoundCutoff)
                .CountAsync(cancellationToken)
                .ConfigureAwait(false);

            var artists = await db.Artists
                .Where(UnaskedArtist)
                .CountAsync(cancellationToken)
                .ConfigureAwait(false);

            var portraits = await db.Artists
                .Where(UnpicturedArtist(NothingFoundCutoff))
                .CountAsync(cancellationToken)
                .ConfigureAwait(false);

            var discographies = await db.Artists
                .Where(UnbrowsedArtist(DiscographyCutoff))
                .CountAsync(cancellationToken)
                .ConfigureAwait(false);

            var articles = await db.Artists.Where(UnreadArtist(NothingFoundCutoff)).CountAsync(cancellationToken)
                .ConfigureAwait(false)
                + await db.ReleaseGroups.Where(UnreadAlbum).CountAsync(cancellationToken)
                    .ConfigureAwait(false);

            var banners = await db.Artists
                .Where(UnbanneredArtist(NothingFoundCutoff))
                .CountAsync(cancellationToken)
                .ConfigureAwait(false);

            var motion = await UnanimatedAlbums(db, NothingFoundCutoff)
                .CountAsync(cancellationToken)
                .ConfigureAwait(false);

            var classicalAlbums = await db.ReleaseGroups
                .Where(UnaskedClassicalAlbum(NothingFoundCutoff))
                .CountAsync(cancellationToken)
                .ConfigureAwait(false);

            var booklets = await UnbookletedAlbums(db, NothingFoundCutoff)
                .CountAsync(cancellationToken)
                .ConfigureAwait(false);

            var words = await UnwordedRecordings(db, NothingFoundCutoff)
                .CountAsync(cancellationToken)
                .ConfigureAwait(false);

            var works = await db.Works
                .Where(UndescribedWork)
                .CountAsync(cancellationToken)
                .ConfigureAwait(false);

            var releases = await UndescribedReleases(db)
                .CountAsync(cancellationToken)
                .ConfigureAwait(false);

            var covers = await UncoveredReleases(db, CoverCutoff).CountAsync(cancellationToken).ConfigureAwait(false)
                + await UncoveredAlbums(db, CoverCutoff).CountAsync(cancellationToken).ConfigureAwait(false);

            var genreDescriptions = (await UnaskedGenresAsync(db, cancellationToken).ConfigureAwait(false)).Count;

            var shopGenres = await db.ReleaseGroups
                .Where(UngenredShopAlbum(NothingFoundCutoff))
                .CountAsync(cancellationToken)
                .ConfigureAwait(false);

            return new EnrichmentPending(
                unasked + personFiled, artists, portraits, discographies, articles, banners, motion, booklets,
                recordings, genres, parentWorks, words, works, releases, covers, classicalAlbums, genreDescriptions,
                shopGenres);
        }
    }

    /// <summary>Starts a pass, or reports why it did not.</summary>
    public EnrichmentOutcomeStatus Start()
    {
        if (!gate.TryEnter(JobKind, out var lease))
        {
            Log.EnrichmentBusy(logger, gate.ActiveKind ?? "other work");
            return new EnrichmentOutcomeStatus(EnrichmentStatus.AlreadyRunning, null);
        }

        var jobId = Guid.CreateVersion7().ToString("N")[..12];

        var cancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.ApplicationStopping);
        _cancellation = cancellation;

        _progress = new EnrichmentProgress(jobId, 0, 0, null);

        _lastError = null;

        _ = Task.Run(
            async () =>
            {
                try
                {
                    _lastCompleted = await RunAsync(jobId, cancellation.Token).ConfigureAwait(false);
                }
#pragma warning disable CA1031 // A background pass must never take the process down.
                catch (Exception cause)
#pragma warning restore CA1031
                {
                    _lastError = cause.Message;
                    Log.EnrichmentAborted(logger, cause.Message);
                }
                finally
                {
                    _progress = null;
                    _cancellation = null;
                    cancellation.Dispose();
                    lease.Dispose();
                    _finished.Release();
                }
            },
            CancellationToken.None);

        return new EnrichmentOutcomeStatus(EnrichmentStatus.Started, jobId);
    }

    /// <summary>Asks the running pass to stop. It finishes the file it is on.</summary>
    public bool Cancel()
    {
        var running = _cancellation;

        if (running is null) return false;

        running.Cancel();
        return true;
    }

    public void Dispose() => _finished.Dispose();

    Task IHostedService.StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>
    /// Stops a running pass and waits for it.
    /// </summary>
    /// <remarks>
    /// Nothing here writes to a file, so an abandoned pass leaves no debris — but
    /// it does hold the gate, and waiting is what makes the next start succeed.
    /// </remarks>
    async Task IHostedService.StopAsync(CancellationToken cancellationToken)
    {
        if (!IsRunning) return;

        Cancel();

        await _finished.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken).ConfigureAwait(false);
    }

    private async Task<EnrichmentSummary> RunAsync(string jobId, CancellationToken cancellationToken)
    {
        var startedAt = clock.UtcNow;
        var elapsed = Stopwatch.StartNew();
        var counts = new Tally();
        var memo = new Memo();

        var pending = (await CountPendingAsync(cancellationToken).ConfigureAwait(false)).Total;

        Log.EnrichmentStarted(logger, jobId, pending);

        _progress = new EnrichmentProgress(jobId, 0, pending, null);

        var lastReport = clock.UtcNow;

        // One loop, driven three times. The two file worklists differ only in how
        // a file reaches a recording, and the artist one shares the shape rather
        // than the subject: claim, ask, commit, report, and no single item may
        // end the pass.
        async Task DrainAsync<T>(
            IAsyncEnumerable<T> work,
            Func<T, Task> handle,
            Func<T, string> pathOf)
        {
            await foreach (var file in work.ConfigureAwait(false))
            {
                try
                {
                    await handle(file).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (ProviderRejectedException)
                {
                    // Not this file's problem — a missing key or a missing
                    // contact, so every remaining file would fail identically.
                    // Stopping on the first is the whole point of the provider
                    // exceptions being two types rather than one.
                    throw;
                }
#pragma warning disable CA1031 // The backstop: no single file may end the pass.
                catch (Exception cause)
#pragma warning restore CA1031
                {
                    counts.Failed++;
                    Log.FileFailed(logger, pathOf(file), cause);
                }

                counts.Examined++;

                var now = clock.UtcNow;

                if (now - lastReport >= ProgressInterval)
                {
                    lastReport = now;
                    var path = pathOf(file);

                    await Report(jobId, counts.Examined, pending, path, "running").ConfigureAwait(false);
                }
            }
        }

        try
        {
            await DrainAsync(
                ClaimAsync(cancellationToken),
                file => HandleAsync(file, counts, memo, cancellationToken),
                file => file.Path).ConfigureAwait(false);

            // Second, so a run that is cancelled part way has done the cheaper
            // work first: these files already have an identity and are only
            // missing their graph, where the first worklist's have neither.
            await DrainAsync(
                ClaimPersonFiledAsync(cancellationToken),
                file => HandlePersonFiledAsync(file, counts, memo, cancellationToken),
                file => file.Path).ConfigureAwait(false);

            // Then every held recording described again — genres, ISRCs and
            // everyone MusicBrainz credits — which the two stages above already
            // did for the files they linked. Before the artists, because a
            // changed credit line mints artists that stage has to describe.
            await DrainAsync(
                ClaimRecordingsAsync(cancellationToken),
                recording => RedescribeAsync(recording, counts, memo, cancellationToken),
                recording => recording.Title).ConfigureAwait(false);

            // Then up the work tree. The stage above mints each movement's
            // parent from the `parts` stub, which names the parent and not the
            // parent's own; asking each parent mints the next one up, and the
            // claim re-reads, so a chain reaches the whole piece in one run.
            await DrainAsync(
                ClaimUnclimbedWorksAsync(cancellationToken),
                work => ClimbAsync(work, counts, cancellationToken),
                work => work.Title).ConfigureAwait(false);

            // Then every work's languages and its place among its parent's
            // parts, after the climb so the parents it minted are asked too;
            // and the ASIN, script and track ids of every release a file is
            // filed under. All of it is tags and nothing else reads it.
            await DrainAsync(
                ClaimPagesAsync(
                    db => db.Works.AsNoTracking().Where(UndescribedWork).OrderBy(w => w.Id)
                        .Select(w => new PendingDescription<WorkId>(w.Id, w.Title, w.Mbid!.Value)),
                    cancellationToken),
                work => DescribeWorkAsync(work, counts, cancellationToken),
                work => work.Title).ConfigureAwait(false);

            await DrainAsync(
                ClaimPagesAsync(
                    db => UndescribedReleases(db).AsNoTracking().OrderBy(r => r.Id)
                        .Select(r => new PendingDescription<ReleaseId>(r.Id, r.Title, r.Mbid!.Value)),
                    cancellationToken),
                release => DescribeReleaseAsync(release, counts, cancellationToken),
                release => release.Title).ConfigureAwait(false);

            // The albums' own genres: one request each, and what a file is
            // tagged with before its recording's.
            await DrainAsync(
                ClaimUngenredAlbumsAsync(cancellationToken),
                album => GenresAsync(album, counts, cancellationToken),
                album => album.Title).ConfigureAwait(false);

            // Third, and last because it depends on the first two: the artists
            // those files just credited are in the catalogue by now, so one
            // stage drains both them and whatever backlog was already there.
            await DrainAsync(
                ClaimArtistsAsync(cancellationToken),
                artist => DescribeAsync(artist, counts, cancellationToken),
                artist => artist.Name).ConfigureAwait(false);

            // A shop's genres for an album MusicBrainz has none for: after the
            // album genres above and the artists' names the shop's record is
            // matched by, and before the classical stage, which picks its
            // albums by genre.
            await ForgetShopGenresAsync(cancellationToken).ConfigureAwait(false);

            await BatchesAsync(
                "shop genres",
                token => ShopGenresAsync(ShopGenresBatchSize, token),
                counts, jobId, pending, cancellationToken).ConfigureAwait(false);

            // Fourth, and not through DrainAsync, because its unit is a set —
            // see PicturesAsync. Last because it is the cheapest thing here by
            // two orders of magnitude: the whole library is a dozen requests, so
            // a run cancelled before it has lost seconds rather than hours.
            await PicturesAsync(counts, jobId, pending, cancellationToken).ConfigureAwait(false);

            // Sixth and seventh, before the discographies for the pictures'
            // reason: both describe what is already here. An article is a
            // batched Wikidata query and then a Wikipedia request each; a
            // banner is a request per artist, but only for artists a release is
            // billed to.
            await BatchesAsync(
                "biographies",
                token => BiographiesAsync(ArticleBatchSize, token),
                counts, jobId, pending, cancellationToken).ConfigureAwait(false);

            // After the biographies, whose gaps its composers' pages fill:
            // Wikipedia's article is asked for first, and kept where it has one.
            var classicalRun = new ClassicalRun();

            await BatchesAsync(
                "classical albums",
                token => ClassicalAsync(ClassicalBatchSize, classicalRun, token),
                counts, jobId, pending, cancellationToken).ConfigureAwait(false);

            await BatchesAsync(
                "album articles",
                token => ReviewsAsync(ArticleBatchSize, token),
                counts, jobId, pending, cancellationToken).ConfigureAwait(false);

            await BatchesAsync(
                "genre descriptions",
                token => GenreDescriptionsAsync(ArticleBatchSize, token),
                counts, jobId, pending, cancellationToken).ConfigureAwait(false);

            await BatchesAsync(
                "artist banners",
                token => BannersAsync(BannerBatchSize, token),
                counts, jobId, pending, cancellationToken).ConfigureAwait(false);

            // The sleeves, after the billing lines and the artists' names the
            // shop's fallback is matched by: an album nobody has opened since it
            // arrived would otherwise reach the tag write with no cover to write.
            var coverRun = new CoverRun();

            await BatchesAsync(
                "album covers",
                token => CoversAsync(CoverBatchSize, coverRun, token),
                counts, jobId, pending, cancellationToken).ConfigureAwait(false);

            // Eighth, after everything else that describes what is here and
            // before the discographies, which only add records nobody owns. Last
            // of the describing stages because it is the slowest of them by far:
            // a few gated requests per album, and two videos to download where
            // there is anything to find.
            await BatchesAsync(
                "album motion art",
                token => MotionAsync(MotionBatchSize, counts, token),
                counts, jobId, pending, cancellationToken).ConfigureAwait(false);

            // Ninth, after the motion art and for its reasons: every edition's
            // listing and a few megabytes of scans per album.
            var bookletRun = new BookletRun();

            await BatchesAsync(
                "album booklets",
                token => BookletsAsync(BookletBatchSize, bookletRun, counts, token),
                counts, jobId, pending, cancellationToken).ConfigureAwait(false);

            // Tenth, the words, for the booklets' reason: they describe what is
            // here, and at up to three gated requests a recording they are the
            // slowest describing stage of all on a first run.
            var lyricsRun = new LyricsRun();

            await BatchesAsync(
                "lyrics",
                token => LyricsAsync(LyricsBatchSize, lyricsRun, counts, token),
                counts, jobId, pending, cancellationToken).ConfigureAwait(false);

            // Fifth, and last — and the reason changed out from under this line
            // when the worklist widened past the followed set. It used to be
            // last because it was the cheapest thing here: a handful of followed
            // rows against stages counting thousands, so a cancelled run lost
            // seconds of it. It is now the catalogue, one gated browse plus the
            // shops per artist, which makes it the *most* expensive stage on the
            // list rather than the least.
            //
            // It stays last anyway, for a reason that survives the change: every
            // stage above writes facts other screens already depend on, and this
            // one only adds records nobody owns. A run cancelled part way should
            // lose the shopping list rather than the catalogue. What a cancelled
            // run now loses is real, though, so `ClaimDiscographiesAsync` drains
            // followed artists first — see the ordering there.
            //
            // The artists it browses for were all in the catalogue before the
            // run started: following somebody mints their row at the moment of
            // the click, not here.
            await DrainAsync(
                ClaimDiscographiesAsync(cancellationToken),
                artist => FetchDiscographyAsync(artist, counts, cancellationToken),
                artist => artist.Name).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Cancelled between files, which is where cancellation is checked.
        }

        var summary = new EnrichmentSummary(
            JobId: jobId,
            StartedAtUtc: startedAt,
            CompletedAtUtc: clock.UtcNow,
            DurationMilliseconds: elapsed.ElapsedMilliseconds,
            Examined: counts.Examined,
            Linked: counts.Linked,
            NoRecording: counts.NoRecording,
            RecordingNotFound: counts.RecordingNotFound,
            Failed: counts.Failed,
            Recordings: memo.Recordings.Count,
            Works: memo.Works.Count,
            Artists: memo.Artists.Count,
            ArtistsDescribed: counts.ArtistsDescribed,
            ArtistsPictured: counts.ArtistsPictured,
            AlbumsAnimated: counts.AlbumsAnimated,
            AlbumsWithBooklets: counts.AlbumsWithBooklets,
            RecordingsWithLyrics: counts.RecordingsWithLyrics,
            Cancelled: cancellationToken.IsCancellationRequested);

        Log.EnrichmentCompleted(
            logger, jobId, counts.Linked, counts.NoRecording, counts.RecordingNotFound,
            counts.Failed, memo.Recordings.Count, memo.Artists.Count, counts.ArtistsDescribed,
            summary.DurationMilliseconds);

        await Report(jobId, counts.Examined, pending, null, "completed").ConfigureAwait(false);

        return summary;
    }

    /// <summary>
    /// The worklist, a page at a time.
    /// </summary>
    /// <remarks>
    /// Paged rather than loaded whole, and each page's rows are stamped before
    /// the next query runs — so an unchanged page means the pass is done. The
    /// <c>seen</c> guard covers the case where a file failed transiently and
    /// stayed pending: without it the same page would be claimed forever.
    /// </remarks>
    private async IAsyncEnumerable<PendingFile> ClaimAsync(
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var seen = new HashSet<MediaFileId>();

        while (!cancellationToken.IsCancellationRequested)
        {
            List<PendingFile> page;

            var scope = scopeFactory.CreateAsyncScope();
            await using (scope.ConfigureAwait(false))
            {
                var db = scope.ServiceProvider.GetRequiredService<FonotecaDbContext>();

                page = await db.MediaFiles
                    .AsNoTracking()
                    .Where(f => f.AcoustId != null
                    && f.RecordingLookupUtc == null
                    && f.IdentityDecidedUtc == null)
                    .OrderBy(f => f.Id)
                    .Select(f => new PendingFile(
                        f.Id, f.Path, f.AcoustId, f.Fingerprint, f.FingerprintDuration))
                    .Take(PageSize)
                    .ToListAsync(cancellationToken)
                    .ConfigureAwait(false);
            }

            var fresh = page.Where(file => seen.Add(file.Id)).ToList();

            if (fresh.Count == 0) yield break;

            foreach (var file in fresh) yield return file;
        }
    }

    /// <summary>
    /// Files a person filed under an album, which have an identity and no graph.
    /// </summary>
    /// <remarks>
    /// <see cref="EnrichmentOutcome.LinkedByPerson"/> says it in as many words:
    /// filing files under an album takes each recording's identity off the
    /// release's track list and fetches no recording, so the catalogue knows
    /// what these files are and cannot say who played on them or what they
    /// perform. On the target library that is 615 files, 433 of them with no
    /// work at all — Beethoven's complete symphonies among them, 33 movements
    /// whose album page had nothing to group by.
    ///
    /// **They cannot be reached by the worklist above, on any of its three
    /// clauses.** These are the files AcoustID never placed, so most carry no
    /// <c>AcoustId</c>; the album screen stamps <c>RecordingLookupUtc</c> when
    /// it files them; and a decision sets <c>IdentityDecidedUtc</c>. Hence a
    /// second worklist rather than a widened one — and it needs no AcoustID turn
    /// at all, because the recording MBID is already in the catalogue.
    ///
    /// A download filed under MusicBrainz's recordings (ADR 0011) is the same
    /// case — an identity and no graph — and joins it until MusicBrainz has been
    /// asked once: <c>RecordingLookupUtc</c> is what takes it off, since its
    /// outcome stays the shop's.
    /// </remarks>
    private static readonly System.Linq.Expressions.Expression<Func<MediaFile, bool>> PersonFiled =
        file => (file.EnrichmentOutcome == EnrichmentOutcome.LinkedByPerson
                || file.EnrichmentOutcome == EnrichmentOutcome.LinkedByAgent
                || (file.EnrichmentOutcome == EnrichmentOutcome.LinkedByProvider && file.RecordingLookupUtc == null))
            && file.Recording != null
            && file.Recording.Mbid != null;

    /// <summary>
    /// The second worklist, a page at a time.
    /// </summary>
    /// <remarks>
    /// Paged like the first, and self-draining for the same reason: a file that
    /// is enriched becomes <see cref="EnrichmentOutcome.Linked"/> and leaves the
    /// predicate, so an unchanged page means the pass is done. The <c>seen</c>
    /// guard covers the rows that stayed — a transient failure, or a recording
    /// MusicBrainz no longer knows.
    /// </remarks>
    private async IAsyncEnumerable<PersonFiledFile> ClaimPersonFiledAsync(
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var seen = new HashSet<MediaFileId>();

        while (!cancellationToken.IsCancellationRequested)
        {
            List<PersonFiledFile> page;

            var scope = scopeFactory.CreateAsyncScope();
            await using (scope.ConfigureAwait(false))
            {
                var db = scope.ServiceProvider.GetRequiredService<FonotecaDbContext>();

                var rows = await db.MediaFiles
                    .AsNoTracking()
                    .Where(PersonFiled)
                    .OrderBy(f => f.Id)
                    .Select(f => new { f.Id, f.Path, Mbid = f.Recording!.Mbid, Shop = f.EnrichmentOutcome == EnrichmentOutcome.LinkedByProvider })
                    .Take(PageSize)
                    .ToListAsync(cancellationToken)
                    .ConfigureAwait(false);

                page = [.. rows.Select(r => new PersonFiledFile(r.Id, r.Path, r.Mbid!.Value, r.Shop))];
            }

            var fresh = page.Where(file => seen.Add(file.Id)).ToList();

            if (fresh.Count == 0) yield break;

            foreach (var file in fresh) yield return file;
        }
    }

    /// <summary>
    /// One person-filed file: recording to rows, with no AcoustID turn spent.
    /// </summary>
    /// <remarks>
    /// The lookup happens outside the scope's transaction, for the reason
    /// <see cref="HandleAsync"/> gives.
    ///
    /// **Nothing here writes <c>RecordingLookupUtc</c> or an outcome other than
    /// <see cref="EnrichmentOutcome.Linked"/>** — but for a download's file, whose
    /// outcome stays the shop's and whose lookup is stamped — and the second half of that is
    /// load-bearing. <c>RecordingNotFound</c> is one of the two values the
    /// by-hand album screen reads as an open question, so writing it onto a file
    /// somebody already answered would put their decision back on the worklist
    /// as a question — undoing the work this pass exists to complete. A file
    /// whose recording MusicBrainz cannot produce keeps
    /// <see cref="EnrichmentOutcome.LinkedByPerson"/>, which is exactly what it
    /// still is, and costs one lookup on the next run. That is a deliberate
    /// exception to the <c>AcoustIdCheckedUtc</c> lesson about recording that we
    /// asked: the MBID came out of MusicBrainz's own release track list and WS/2
    /// follows merges, so the case is pathological rather than routine, and
    /// paying for it is cheaper than a column that has to be cleared by hand.
    /// </remarks>
    private async Task HandlePersonFiledAsync(
        PersonFiledFile file,
        Tally counts,
        Memo memo,
        CancellationToken cancellationToken)
    {
        MusicBrainzRecording? recording;
        MusicBrainzWork? work = null;

        try
        {
            if (!memo.Recordings.TryGetValue(file.Mbid, out recording))
            {
                recording = await musicBrainz
                    .GetRecordingAsync(file.Mbid, cancellationToken)
                    .ConfigureAwait(false);

                memo.Recordings[file.Mbid] = recording;
            }

            if (recording is not null)
            {
                work = await WorkForAsync(recording, memo, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (ProviderUnavailableException cause)
        {
            counts.Failed++;
            Log.FileNotEnriched(logger, file.Path, EnrichmentOutcome.LookupFailed, cause.Message);
            return;
        }

        if (recording is null)
        {
            counts.RecordingNotFound++;

            // Formatted before the call, not inside it: the analyser objects to
            // work done for a log line that may be disabled.
            var missing = file.Mbid.Value.ToString();

            Log.FileNotEnriched(
                logger, file.Path, EnrichmentOutcome.RecordingNotFound, missing);

            // A download's file is asked once (rule 1); a person's keeps being
            // asked, for the reason above.
            if (file.Shop) await StampAsync(file.Id, cancellationToken).ConfigureAwait(false);

            return;
        }

        var scope = scopeFactory.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            var db = scope.ServiceProvider.GetRequiredService<FonotecaDbContext>();

            var row = await db.MediaFiles
                .FirstOrDefaultAsync(f => f.Id == file.Id, cancellationToken)
                .ConfigureAwait(false);

            // Absent means a scan removed it while we were working.
            if (row is null) return;

            var writer = new CatalogueWriter(db, memo.Artists, clock);

            row.RecordingId = await writer
                .UpsertAsync(recording, work, cancellationToken, file.Mbid)
                .ConfigureAwait(false);

            // Now it is what the value promises: linked, with its artists. A
            // download's stays the shop's answer, now asked of MusicBrainz too.
            if (file.Shop) row.RecordingLookupUtc = clock.UtcNow;
            else row.EnrichmentOutcome = EnrichmentOutcome.Linked;

            counts.Linked++;

            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Records that MusicBrainz was asked about a download's file and had no such recording.</summary>
    private async Task StampAsync(MediaFileId id, CancellationToken cancellationToken)
    {
        var scope = scopeFactory.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            var db = scope.ServiceProvider.GetRequiredService<FonotecaDbContext>();

            await db.MediaFiles
                .Where(f => f.Id == id)
                .ExecuteUpdateAsync(update => update.SetProperty(f => f.RecordingLookupUtc, clock.UtcNow), cancellationToken)
                .ConfigureAwait(false);
        }
    }

    /// <summary>
    /// One file: cluster to recording, recording to rows, all in a single scope.
    /// </summary>
    /// <remarks>
    /// The lookups happen <i>outside</i> the scope's transaction on purpose. A
    /// MusicBrainz round trip is tens of milliseconds against a mirror and up to
    /// ten seconds against the public server, and holding a database connection
    /// open across it would tie the connection pool to somebody else's latency.
    /// </remarks>
    private async Task HandleAsync(
        PendingFile file,
        Tally counts,
        Memo memo,
        CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;

        var resolved = await ResolveAsync(file, memo, cancellationToken).ConfigureAwait(false);

        var scope = scopeFactory.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            var db = scope.ServiceProvider.GetRequiredService<FonotecaDbContext>();

            var row = await db.MediaFiles
                .FirstOrDefaultAsync(f => f.Id == file.Id, cancellationToken)
                .ConfigureAwait(false);

            // Absent means a scan removed it while we were working. Nothing to
            // update, and nothing wrong.
            if (row is null) return;

            if (resolved.Outcome == EnrichmentOutcome.LookupFailed)
            {
                // Transient. RecordingLookupUtc stays null, so the row stays on
                // the worklist and the next run retries it.
                counts.Failed++;
                Log.FileNotEnriched(logger, file.Path, resolved.Outcome, resolved.Detail);
                return;
            }

            row.RecordingLookupUtc = now;
            row.EnrichmentOutcome = resolved.Outcome;

            // Refreshed on every pass that asks, so the freshest answer wins.
            // Written after the LookupFailed return above, because a lookup that
            // did not answer has no evidence to record and must not overwrite the
            // evidence already there.
            if (resolved.Matches is { } matches)
            {
                row.AcoustIdMatchesJson = AcoustIdEvidence.Serialise(matches);
                row.AcoustIdMatchesUtc = now;
            }

            if (resolved.Recording is { } recording)
            {
                var writer = new CatalogueWriter(db, memo.Artists, clock);

                row.RecordingId = await writer
                    .UpsertAsync(recording, resolved.Work, cancellationToken, resolved.Asked)
                    .ConfigureAwait(false);

                counts.Linked++;
            }
            else
            {
                switch (resolved.Outcome)
                {
                    case EnrichmentOutcome.NoRecording: counts.NoRecording++; break;
                    default: counts.RecordingNotFound++; break;
                }

                Log.FileNotEnriched(logger, file.Path, resolved.Outcome, resolved.Detail);
            }

            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>A file that has a recording MBID already, and needs its graph.</summary>
    /// <param name="Shop">Filed by a download, whose outcome stays the shop's and whose lookup is stamped.</param>
    private sealed record PersonFiledFile(MediaFileId Id, string Path, Mbid Mbid, bool Shop);

    /// <summary>
    /// Artists nobody has asked MusicBrainz about — the third worklist.
    /// </summary>
    /// <remarks>
    /// <b>Every unasked artist, not only the ones this run credited.</b> The
    /// obvious wiring is to drain <c>Memo.Artists</c>, which is already sitting
    /// there holding exactly the artists <see cref="CatalogueWriter"/> touched —
    /// and it is wrong in the direction that is hard to notice: a library whose
    /// files are all enriched has an empty file worklist, so the pass would
    /// touch no artists, so it would describe none. The 2,838 artists already in
    /// the catalogue when this was written would have needed every file
    /// re-enriched to be reached. Keyed on the artist's own column instead, the
    /// backlog and the new arrivals are the same query.
    ///
    /// <c>Mbid != null</c> is a real filter and not defensive noise: nothing
    /// mints an artist without one today, but a name is not something
    /// MusicBrainz can be asked about, and a null here would be an infinite
    /// worklist rather than a failure.
    /// </remarks>
    private static readonly System.Linq.Expressions.Expression<Func<Artist, bool>> UnaskedArtist =
        artist => artist.LookupUtc == null && artist.Mbid != null;

    /// <summary>
    /// The third worklist, a page at a time.
    /// </summary>
    /// <remarks>
    /// Paged and self-draining like the two above it, and the <c>seen</c> guard
    /// covers the same case: an artist whose lookup failed transiently keeps a
    /// null stamp and would otherwise be claimed forever.
    /// </remarks>
    private async IAsyncEnumerable<PendingArtist> ClaimArtistsAsync(
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var seen = new HashSet<ArtistId>();

        while (!cancellationToken.IsCancellationRequested)
        {
            List<PendingArtist> page;

            var scope = scopeFactory.CreateAsyncScope();
            await using (scope.ConfigureAwait(false))
            {
                var db = scope.ServiceProvider.GetRequiredService<FonotecaDbContext>();

                page = await db.Artists
                    .AsNoTracking()
                    .Where(UnaskedArtist)
                    .OrderBy(a => a.Id)
                    .Select(a => new PendingArtist(a.Id, a.Name, a.Mbid!.Value))
                    .Take(PageSize)
                    .ToListAsync(cancellationToken)
                    .ConfigureAwait(false);
            }

            var fresh = page.Where(artist => seen.Add(artist.Id)).ToList();

            if (fresh.Count == 0) yield break;

            foreach (var artist in fresh) yield return artist;
        }
    }

    /// <summary>
    /// Artists nobody has asked for a discography — the fifth worklist.
    /// </summary>
    /// <remarks>
    /// <b>Every artist with an MBID, not only the followed ones.</b> This was the
    /// followed set, and that made a record reachable only for somebody already
    /// followed: <c>ArtistCredit.ReleaseGroupId</c> is written by this browse and
    /// by nothing else, so every other artist's page showed an empty discography
    /// — not a filtered one, an unfetched one — and the only way to find an album
    /// was to follow its artist first. Measured on this library when it changed,
    /// 27 artists of 3,004 had ever been browsed.
    ///
    /// <b>The clock-driven re-ask stays followed-only, and that asymmetry is the
    /// design rather than an oversight.</b> An artist nobody has browsed is asked
    /// about once; a followed one is asked again when
    /// <see cref="DiscographyCutoff"/> says their answer has gone stale. Widening
    /// the re-ask as well would multiply a weekly sweep by a hundred — see that
    /// property's own remarks on why it is affordable at all — and would buy no
    /// monitoring, because <c>ReleaseGroup.Monitored</c> means "released after
    /// you followed them" and is undefined for an artist nobody follows.
    ///
    /// <b>It does cost something, and monitoring is not the whole of it.</b> An
    /// unfollowed artist's discography is fetched once and then frozen: nothing
    /// in the application clears <c>DiscographyLookupUtc</c>, so a record they
    /// release afterwards is invisible on their page for good, and the complaint
    /// this widening answers — an album nobody can find — comes back for
    /// everything released after the one browse. Re-asking is the hand-written
    /// <c>UPDATE</c> this codebase already documents for <c>AcoustIdCheckedUtc</c>.
    /// Following the artist is the supported way to keep their page current, and
    /// that is a real limitation rather than a tidy division of labour.
    ///
    /// The stamp rather than "has any credited release group" for the reason
    /// every other stamp in this file exists: an artist MusicBrainz credits with
    /// nothing would otherwise be browsed for again on every run forever.
    /// </remarks>
    private static System.Linq.Expressions.Expression<Func<Artist, bool>> UnbrowsedArtist(
        DateTimeOffset cutoff) =>
        artist => artist.Mbid != null
            && (artist.DiscographyLookupUtc == null
                || (artist.Followed && artist.DiscographyLookupUtc < cutoff));

    /// <summary>
    /// How stale a discography may be before this pass asks again.
    /// </summary>
    /// <remarks>
    /// <b>The clause that makes monitoring possible, and one of the few
    /// clock-driven re-asks in the application</b> (the other here is
    /// <see cref="NothingFoundRetryAfter"/>). Keyed on the stamp being null alone — which
    /// is what every other worklist here does and what this one did — a followed
    /// artist is browsed once and never again, so "released after you followed
    /// them" has nothing to compare against and <c>ReleaseGroup.Monitored</c>
    /// could never become true for anybody.
    ///
    /// It is affordable only because of what it re-asks about: the followed set,
    /// a few dozen artists at one gated browse each. The same idea applied to any
    /// file-keyed worklist would re-ask about a hundred thousand rows, which is
    /// exactly why <c>AcoustIdCheckedUtc</c> and friends stay keyed on null
    /// forever and are re-asked by a hand-written <c>UPDATE</c>.
    ///
    /// Clamped at both ends rather than floored at one. Zero means "re-ask on
    /// every run", which is a legitimate thing to configure and costs one browse
    /// per followed artist per press; negative would put the cutoff in the
    /// future and re-ask identically, so it is floored rather than rejected.
    ///
    /// <b>The ceiling is the one that matters, because without it a setting
    /// takes the application down.</b> <see cref="TimeSpan.FromDays"/> throws
    /// <see cref="OverflowException"/> past about ten million days, and this
    /// property is read by <c>CountPendingAsync</c> — which the dashboard polls.
    /// So a fat-fingered <c>Fonoteca:DiscographyRecheckDays</c> would not
    /// misconfigure the re-ask, it would 500 the status endpoint on a timer,
    /// nowhere near the setting that caused it. Ten years is past any useful
    /// value and cannot overflow.
    ///
    /// The ceiling is a real narrowing and not only a crash guard: anything from
    /// ten years up to about ten million days used to work and now silently
    /// clamps. Both mean "never re-ask in practice", so nothing is lost, but it
    /// is a behaviour change rather than a pure fix.
    /// </remarks>
    private DateTimeOffset DiscographyCutoff =>
        clock.UtcNow
        - TimeSpan.FromDays(Math.Clamp(options.Value.DiscographyRecheckDays, 0, MaxRecheckDays));

    /// <summary>The widest re-ask interval that cannot overflow a <see cref="TimeSpan"/>.</summary>
    private const int MaxRecheckDays = 3_650;

    /// <summary>The fifth worklist, a page at a time.</summary>
    private async IAsyncEnumerable<PendingArtist> ClaimDiscographiesAsync(
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var seen = new HashSet<ArtistId>();

        // Read once, not per page: the cutoff must not slide forward while the
        // pass drains, or an artist browsed early in a long run falls back onto
        // the worklist before that run has finished.
        var cutoff = DiscographyCutoff;

        while (!cancellationToken.IsCancellationRequested)
        {
            List<PendingArtist> page;

            var scope = scopeFactory.CreateAsyncScope();
            await using (scope.ConfigureAwait(false))
            {
                var db = scope.ServiceProvider.GetRequiredService<FonotecaDbContext>();

                // Followed first, and that ordering earns its keep now the
                // worklist is the catalogue rather than a handful of rows. This
                // drain is thousands of gated browses and a person can cancel it
                // — so the artists somebody said they cared about are the ones
                // that must not be left to a run that does not finish. Within
                // each half the id order is the stable one the paging needs.
                page = await db.Artists
                    .AsNoTracking()
                    .Where(UnbrowsedArtist(cutoff))
                    .OrderByDescending(a => a.Followed)
                    .ThenBy(a => a.Id)
                    .Select(a => new PendingArtist(a.Id, a.Name, a.Mbid!.Value))
                    .Take(PageSize)
                    .ToListAsync(cancellationToken)
                    .ConfigureAwait(false);
            }

            var fresh = page.Where(artist => seen.Add(artist.Id)).ToList();

            if (fresh.Count == 0) yield break;

            foreach (var artist in fresh) yield return artist;
        }
    }

    /// <summary>
    /// Writes down what MusicBrainz says one artist released.
    /// </summary>
    /// <remarks>
    /// <b>Every release group is stored, and the rule that hides most of them
    /// runs when somebody opens the page.</b> A discography is mostly
    /// compilations and live bootlegs, and cutting here would make the stored
    /// answer a function of a rule — so changing the rule would mean re-browsing
    /// for every artist in the catalogue at a turn each, which since this
    /// worklist widened past the followed set is thousands rather than dozens.
    /// <c>Discography.IsGap</c> is applied in <c>CatalogueEndpoints.GetArtist</c>
    /// instead.
    ///
    /// <b>The groups are minted through the attribution pass's own writer.</b>
    /// Two pressings of an album share a release group by definition and two
    /// artists share one whenever they collaborated, so a second upsert here
    /// would duplicate rows and die on <c>IX_ReleaseGroups_Mbid</c> — the
    /// failure that writer's memo already exists to prevent, and which took out
    /// 51 components in one live run before it did.
    /// </remarks>
    private async Task FetchDiscographyAsync(
        PendingArtist artist,
        Tally counts,
        CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;

        MusicBrainzDiscography browse;

        try
        {
            browse = await musicBrainz
                .BrowseReleaseGroupsForArtistAsync(artist.Mbid, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (ProviderUnavailableException cause)
        {
            // Transient. The stamp stays null, so the row stays on the worklist
            // and the next run retries it — the same bargain DescribeAsync takes.
            counts.Failed++;
            Log.DiscographyNotFetched(logger, artist.Name, cause.Message);
            return;
        }

        var released = browse.Groups;

        var scope = scopeFactory.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            var db = scope.ServiceProvider.GetRequiredService<FonotecaDbContext>();

            var row = await db.Artists
                .FirstOrDefaultAsync(a => a.Id == artist.Id, cancellationToken)
                .ConfigureAwait(false);

            // Unfollowed, or removed, since the page was claimed. Nothing to
            // record and nothing wrong.
            if (row is null) return;

            // Stamped whether or not MusicBrainz credited them with anything.
            // "We asked and they have released nothing else" is an answer, and a
            // row left unstamped on it is re-asked about on every run forever.
            row.DiscographyLookupUtc = now;

            if (released.Count == 0)
            {
                Log.DiscographyNotFetched(logger, artist.Name, "no release groups");
            }

            var writer = new ReleaseAttributionService.ReleaseWriter(db);

            // The credits this artist already has on release groups, so a second
            // run over the same artist adds none. EF queries the database rather
            // than the change tracker, so this is read once up front and added to
            // as we go — the same trap the writer's own memos exist for.
            var already = (await db.ArtistCredits
                    .Where(credit => credit.ArtistId == artist.Id && credit.ReleaseGroupId != null)
                    .Select(credit => credit.ReleaseGroupId!.Value)
                    .ToListAsync(cancellationToken)
                    .ConfigureAwait(false))
                .ToHashSet();

            // Records this artist released at or after somebody followed them,
            // among those they were not already credited with. Collected rather
            // than flagged in place because the writer hands back an id and the
            // entity it minted is not necessarily loaded — see the monitoring
            // loop below.
            var arrived = new List<ReleaseGroupId>();

            foreach (var group in released)
            {
                var groupId = await writer
                    .UpsertGroupAsync(
                        group.Id,
                        group.Title,
                        cancellationToken,
                        group.PrimaryType,
                        group.SecondaryTypes,
                        group.FirstReleaseYear)
                    .ConfigureAwait(false);

                if (!already.Add(groupId)) continue;

                if (Discography.IsNewRelease(row.FollowedUtc, group.FirstReleaseYear))
                {
                    arrived.Add(groupId);
                }

                // Position 0 and no join phrase: this is not a printed billing
                // line, it is "MusicBrainz credits this artist with this record".
                // Inventing a position would corrupt the ordering for anything
                // that ever reads a real credit line off a release group.
                db.ArtistCredits.Add(new ArtistCredit
                {
                    Id = Guid.CreateVersion7(),
                    ArtistId = artist.Id,
                    ReleaseGroupId = groupId,
                    Position = 0,
                });
            }

            // A group MusicBrainz no longer credits them with — merged into
            // another, or deleted — loses its credit, or it sits on the missing
            // shelf forever beside the album it was merged into. Only groups with
            // an MBID: a shop's record was never in this browse to drop out of it.
            // And only on a complete, non-empty answer: a mirror mid-replication
            // returns a prefix, and pruning past the cut would have the next full
            // browse re-add the back catalogue as arrivals and monitor all of it.
            // The scan's rule, that absence is not deletion.
            if (browse.Complete && released.Count > 0)
            {
                var browsed = released.Select(group => group.Id).ToHashSet();

                var dropped = (await db.ReleaseGroups
                        .AsNoTracking()
                        .Where(group => group.Mbid != null && already.Contains(group.Id))
                        .Select(group => new { group.Id, group.Mbid })
                        .ToListAsync(cancellationToken)
                        .ConfigureAwait(false))
                    .Where(group => !browsed.Contains(group.Mbid!.Value))
                    .Select(group => (ReleaseGroupId?)group.Id)
                    .ToList();

                if (dropped.Count > 0)
                {
                    db.ArtistCredits.RemoveRange(await db.ArtistCredits
                        .Where(credit => credit.ArtistId == artist.Id
                            && dropped.Contains(credit.ReleaseGroupId))
                        .ToListAsync(cancellationToken)
                        .ConfigureAwait(false));
                }
            }

            await DiscoverAsync(db, artist, row.FollowedUtc, counts, cancellationToken)
                .ConfigureAwait(false);

            // A record released at or after somebody followed this artist is
            // monitored; their back catalogue is not. `FindAsync`
            // rather than a query, because the writer has either just Added
            // these or loaded them a moment ago — both are in the change
            // tracker, which `FindAsync` checks before it touches the database,
            // and an Added row no query would find yet is exactly the common
            // case here.
            foreach (var id in arrived)
            {
                var record = await db.ReleaseGroups
                    .FindAsync([id], cancellationToken)
                    .ConfigureAwait(false);

                if (record is not null) record.Monitored = true;
            }

            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// What the shops say this artist released, for records the catalogue has no row for.
    /// </summary>
    /// <remarks>
    /// <b>A failure here must never cost the MusicBrainz answer.</b> The browse
    /// above has already succeeded and the artist is about to be stamped;
    /// letting a shop's failure escape would leave the stamp unwritten, discard a
    /// perfectly good discography and re-ask for it on every run. So every source
    /// is caught individually and the pass carries on — which is the lesson
    /// <c>BetterPictureAsync</c> already paid for in its own words, where a Qobuz
    /// outage meant no artist got a picture at all.
    ///
    /// <b><see cref="ProviderException"/>, not just the unavailable half, and the
    /// difference is not pedantry.</b> <c>QobuzClient.Diagnose</c> treats only
    /// 429, 408 and 5xx as transient; every other non-2xx — <b>401 included</b> —
    /// is a <c>ProviderRejectedException</c>. The user auth token comes from a
    /// signed-in web player session, so it expiring is routine rather than
    /// exotic. Caught narrowly, that exception escapes to <c>DrainAsync</c>,
    /// which rethrows rejections deliberately, and the whole pass aborts — having
    /// first discarded this artist's groups, credits and stamp with the unsaved
    /// scope.
    ///
    /// <b>That rethrow is right for MusicBrainz and wrong here</b>, which is why
    /// the catch belongs at this level rather than that one: a missing AcoustID
    /// key should stop a pass on the first file instead of the
    /// hundred-thousandth, because nothing downstream can work without it. A shop
    /// is supplementary by construction — the catalogue half has already
    /// succeeded — so its refusal is worth a line and nothing more.
    ///
    /// <b>Written to <c>DiscoveredRecords</c>, not to <c>ReleaseGroups</c>, and
    /// that separation is the whole design.</b> What a shop says is a question —
    /// <see cref="IReleaseDiscovery"/> puts it in those words — and a question
    /// written into the catalogue's own album table becomes a fact nothing can
    /// retract: credited to the artist, counted in their discography, and
    /// unreachable by the prune above, which only considers rows carrying an
    /// MBID. Measured before this changed, 38,487 of this library's 180,625
    /// release groups were shop guesses in that shape, and not one of them could
    /// ever stop being reported as missing — not even by buying the record,
    /// because the files land under the MusicBrainz group instead.
    ///
    /// <b>Every field the source stated is kept, including the ones nothing
    /// reads yet.</b> The old path took the title and the year and dropped the
    /// barcode, the source's own id and the cover — then the missing barcode was
    /// written up as the reason a discovered record could never be recognised as
    /// a MusicBrainz one. That is an earlier pass deciding what a later pass is
    /// allowed to learn, which is the one thing no pass here may do.
    ///
    /// <b>Nothing is judged on the way in.</b> No title match against what the
    /// library holds, no <c>Discography.MinimumTracksToOffer</c>: both are rules about
    /// these rows rather than facts about them, and both now run where the shelf
    /// is built — so changing either costs a page load instead of re-asking a
    /// shop about every artist in the catalogue. <c>CLAUDE.md</c>'s standing
    /// bargain: what is cached is answers, never rankings.
    ///
    /// <b>A row without a source id is not written at all</b>, because it is the
    /// one thing that makes the row updatable rather than re-minted the next time
    /// the shop rewords its own title. That is a refusal to record something
    /// unidentifiable, not a filter on what the shelf may show.
    ///
    /// <b><see cref="DiscoveredRecord.Monitored"/> is set on the way in and never
    /// touched again.</b> A record the artist released at or after somebody
    /// followed them is wanted, on the same terms as a MusicBrainz one; every
    /// later sighting updates what the shop says and leaves the person's answer
    /// alone.
    /// </remarks>
    /// <param name="followedUtc">
    /// <c>Artist.FollowedUtc</c>, which is what <c>Discography.IsNewRelease</c>
    /// measures from. Deliberately not "has this shop been asked before": that
    /// reading is what marked every followed artist's whole Qobuz catalogue
    /// wanted the first time this source was asked about somebody MusicBrainz had
    /// already answered for.
    /// </param>
    private async Task DiscoverAsync(
        FonotecaDbContext db,
        PendingArtist artist,
        DateTimeOffset? followedUtc,
        Tally counts,
        CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;

        // Read once, up front, keyed the way the unique index is. EF queries the
        // database rather than the change tracker, so a row added a moment ago in
        // this same scope is invisible to a second query — the trap three live
        // unique-index collisions in this codebase already came from.
        var known = (await db.DiscoveredRecords
                .Where(record => record.ArtistId == artist.Id)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false))
            .ToDictionary(record => (record.Source, record.SourceId));

        foreach (var (name, source) in ReleaseSources)
        {
            DiscoveredReleases found;

            try
            {
                found = await source
                    .FindAsync(new ArtistToPicture(artist.Mbid, artist.Name), cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (ProviderException cause)
            {
                Log.ReleasesNotDiscovered(logger, name, artist.Name, cause.Message);
                continue;
            }

            foreach (var record in found.Releases)
            {
                if (string.IsNullOrWhiteSpace(record.Title)) continue;

                if (string.IsNullOrWhiteSpace(record.SourceId)) continue;

                if (known.TryGetValue((name, record.SourceId), out var seen))
                {
                    // The shop's answer, refreshed. A retitled row, a barcode
                    // they have since filled in, a new sleeve — all of it is
                    // theirs to restate, and none of it is `Monitored`, which is
                    // the one column here a person owns.
                    seen.Title = record.Title;
                    seen.Year = record.Year;
                    seen.Barcode = record.Barcode;
                    seen.CoverUrl = record.CoverUrl;
                    seen.TrackCount = record.TrackCount;
                    seen.HiRes = record.HiRes;
                    seen.MaximumBitDepth = record.MaximumBitDepth;
                    seen.MaximumSamplingRate = record.MaximumSamplingRate;
                    seen.SeenUtc = now;
                    continue;
                }

                var minted = new DiscoveredRecord
                {
                    Id = DiscoveredRecordId.New(),
                    ArtistId = artist.Id,
                    Source = name,
                    SourceId = record.SourceId,
                    Title = record.Title,
                    Year = record.Year,
                    Barcode = record.Barcode,
                    CoverUrl = record.CoverUrl,
                    TrackCount = record.TrackCount,
                    HiRes = record.HiRes,
                    MaximumBitDepth = record.MaximumBitDepth,
                    MaximumSamplingRate = record.MaximumSamplingRate,
                    Monitored = Discography.IsNewRelease(followedUtc, record.Year),
                    FoundUtc = now,
                    SeenUtc = now,
                };

                db.DiscoveredRecords.Add(minted);
                known[(name, record.SourceId)] = minted;

                counts.RecordsDiscovered++;
            }
        }
    }

    /// <summary>
    /// Artists nobody has looked for a picture of — the fourth worklist.
    /// </summary>
    /// <remarks>
    /// Deliberately not <see cref="UnaskedArtist"/> and deliberately not
    /// <c>PortraitUrl == null</c>. The first would tie a picture to a
    /// description and the 2,902 artists this catalogue already holds were all
    /// described before pictures existed — sharing the stamp means re-asking
    /// MusicBrainz about every one of them, at a gated turn each, to find out
    /// what they look like. The second is the mistake this codebase has now paid
    /// for five times: keyed on the answer, the 73 artists in 307 that Wikidata
    /// holds no image for are asked about on every run forever.
    ///
    /// <b>No partial index, where <c>LookupUtc</c> has one.</b> The asymmetry is
    /// deliberate rather than an omission: measured on the real catalogue, the
    /// sequential scan behind this is 0.9ms over 2,906 rows, and the panel polls
    /// it every five seconds. An index for that is a write cost on every artist
    /// upsert to save under a millisecond on a read nobody is waiting for. It
    /// becomes worth adding at the same point the artists table does — which is
    /// a long way past a hundred thousand files, since a library has an order of
    /// magnitude fewer artists than tracks.
    /// </remarks>
    private static System.Linq.Expressions.Expression<Func<Artist, bool>> UnpicturedArtist(
        DateTimeOffset cutoff) =>
        artist => artist.Mbid != null
            && (artist.PortraitLookupUtc == null
                || (artist.PortraitUrl == null && artist.PortraitLookupUtc < cutoff));

    /// <summary>
    /// How long "no source had one" is believed for a picture, an article or a
    /// banner: a week, as for an album cover (<c>CoverRetryAfter</c>).
    /// </summary>
    /// <remarks>
    /// These sources gain artists all the time, and a nothing-found stamp that
    /// never expires freezes the page at whatever the first run knew — six
    /// followed artists here were stamped "no biography, no banner" on one day
    /// and would never have been asked again. What was found is kept for good:
    /// only an answer of nothing is re-asked. The stamp still goes on either way,
    /// so within the week nothing is asked twice.
    /// </remarks>
    public static readonly TimeSpan NothingFoundRetryAfter = TimeSpan.FromDays(7);

    private DateTimeOffset NothingFoundCutoff => clock.UtcNow - NothingFoundRetryAfter;

    /// <summary>
    /// Find a picture for every artist that has not been looked for.
    /// </summary>
    /// <remarks>
    /// <b>The one stage here whose unit is a batch, which is why it does not go
    /// through <c>DrainAsync</c>.</b> Every other worklist in this application is
    /// per item because every other provider answers about one thing and queues
    /// behind a gate at one request a second; asked that way this stage would be
    /// 2,902 turns and the better part of an hour. Wikidata's query language
    /// takes a list, so the same question is a dozen requests, and the shape of
    /// the loop has to match the shape of the question rather than the shape of
    /// its neighbours.
    ///
    /// <b>Every artist in the batch is stamped, found or not, in the same
    /// <c>SaveChanges</c> as the pictures.</b> That is what makes the worklist
    /// reach empty — see <see cref="UnpicturedArtist"/> — and doing it in one
    /// save is what stops a crash mid-batch recording "we asked" for artists
    /// whose answer was lost.
    ///
    /// <b>A failed batch stamps nothing and ends the stage.</b> Nothing is known
    /// about any artist in it, so leaving them null is the honest record and the
    /// next run retries them; ending rather than continuing is not politeness
    /// but termination — the claim query is keyed on the stamp, so a batch that
    /// fails without stamping is a batch the next iteration claims again,
    /// forever. The two file worklists solve the same problem with a
    /// <c>seen</c> set because their unit is small enough to skip past; here the
    /// whole remaining worklist is behind one failure, and a service that just
    /// refused a request is not one to ask eleven more times.
    ///
    /// <b>Nothing but cancellation leaves this method, and the claim and the
    /// save are inside the guard rather than around it.</b> The drains above
    /// rethrow <see cref="ProviderRejectedException"/> so a missing key stops
    /// the pass on the first file instead of the hundred-thousandth — but they
    /// are the first three stages, and this is the last. A throw from here
    /// unwinds past the summary, so <c>_lastCompleted</c> is never assigned and
    /// a run that did every file and every artist reports nothing at all,
    /// because it could not find a photograph. Ending the stage achieves
    /// everything the rethrow would: there is no later work to protect.
    ///
    /// The database calls are inside for the same reason and it is not
    /// theoretical symmetry — an exception out of the claim or the save is the
    /// one thing here that is not the provider's fault, and it is the case where
    /// discarding a completed run's summary would be least explicable.
    /// </remarks>
    private async Task PicturesAsync(
        Tally counts,
        string jobId,
        int pending,
        CancellationToken cancellationToken)
    {
        var size = Math.Max(portraitOptions.Value.BatchSize, 1);

        // Read once for the run rather than per batch: it is a scan of every
        // credit in the catalogue, it does not move while a pass holds the gate,
        // and there are a dozen batches.
        var shelf = await AlbumArtistMbidsAsync(cancellationToken).ConfigureAwait(false);

        var down = new HashSet<string>(StringComparer.Ordinal);

        while (!cancellationToken.IsCancellationRequested)
        {
            PictureBatch batch;

            try
            {
                batch = await PictureBatchAsync(
                        size, shelf, down, counts, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
#pragma warning disable CA1031 // The backstop: see the remarks. Nothing else leaves here.
            catch (Exception cause)
#pragma warning restore CA1031
            {
                counts.Failed++;
                Log.PicturesNotFound(logger, size, cause.Message);
                return;
            }

            if (batch.Claimed == 0) return;

            counts.Examined += batch.Claimed;

            await Report(jobId, counts.Examined, pending, "artist pictures", "running")
                .ConfigureAwait(false);
        }
    }

    /// <summary>
    /// The MusicBrainz ids of the artists an album is billed to.
    /// </summary>
    /// <remarks>
    /// <c>CatalogueEndpoints.AlbumArtistsAsync</c> is the rule and this is the
    /// only translation: it answers in <see cref="ArtistId"/> because that is
    /// what the catalogue keys an artist on, and the picture sources are keyed on
    /// MBIDs because that is what a provider can be asked about. Artists with no
    /// MBID drop out, which is the same set <see cref="UnpicturedArtist"/>
    /// already excludes.
    /// </remarks>
    private async Task<IReadOnlySet<Mbid>> AlbumArtistMbidsAsync(
        CancellationToken cancellationToken)
    {
        var scope = scopeFactory.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            var db = scope.ServiceProvider.GetRequiredService<FonotecaDbContext>();

            var billed = await Endpoints.CatalogueEndpoints
                .AlbumArtistsAsync(db, cancellationToken)
                .ConfigureAwait(false);

            var mbids = await db.Artists
                .AsNoTracking()
                .Where(artist => artist.Mbid != null && billed.Contains(artist.Id))
                .Select(artist => artist.Mbid!.Value)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);

            return mbids.ToHashSet();
        }
    }

    /// <summary>
    /// One batch: claim, ask, and stamp every artist in it. Returns how many
    /// were claimed, which is zero when the worklist is empty.
    /// </summary>
    /// <remarks>
    /// Separate from <see cref="PicturesAsync"/> only so that one <c>try</c> can
    /// cover the claim, the lookup and the save together — see its remarks.
    /// </remarks>
    private async Task<PictureBatch> PictureBatchAsync(
        int size,
        IReadOnlySet<Mbid> shelf,
        HashSet<string> down,
        Tally counts,
        CancellationToken cancellationToken)
    {
        List<PendingArtist> page;

        var claim = scopeFactory.CreateAsyncScope();
        await using (claim.ConfigureAwait(false))
        {
            var db = claim.ServiceProvider.GetRequiredService<FonotecaDbContext>();

            page = await db.Artists
                .AsNoTracking()
                .Where(UnpicturedArtist(NothingFoundCutoff))
                .OrderBy(a => a.Id)
                .Select(a => new PendingArtist(a.Id, a.Name, a.Mbid!.Value))
                .Take(size)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
        }

        if (page.Count == 0) return new PictureBatch(0);

        var wanted = page
            .Select(artist => new ArtistToPicture(artist.Mbid, artist.Name))
            .ToList();

        // The source that covers everyone, first and unguarded: a failure here
        // means nothing is known about any artist in the batch, so it ends the
        // stage without stamping. Asking it first is also what keeps a Wikidata
        // outage from spending a batch of Qobuz's hourly allowance to be thrown
        // away.
        //
        // Outside the scope, like every other lookup here, so a round trip does
        // not hold a connection from the pool.
        var found = new Dictionary<Mbid, Uri>(
            await portraits.FindAsync(wanted, cancellationToken).ConfigureAwait(false));

        // And the better picture, for the artists a person actually browses.
        // Overwriting rather than filling in: these are the preferred sources,
        // so an artist Wikidata also answered for gets the better photograph.
        var billed = wanted.Where(artist => shelf.Contains(artist.Id)).ToList();

        var upgraded = await UpgradeAsync(billed, down, counts, cancellationToken)
            .ConfigureAwait(false);

        foreach (var better in upgraded)
        {
            found[better.Key] = better.Value;
        }

        var stampedAt = StoreTime.ToStorePrecision(clock.UtcNow);

        var save = scopeFactory.CreateAsyncScope();
        await using (save.ConfigureAwait(false))
        {
            var db = save.ServiceProvider.GetRequiredService<FonotecaDbContext>();

            var ids = page.Select(artist => artist.Id).ToList();

            var rows = await db.Artists
                .Where(artist => ids.Contains(artist.Id))
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);

            foreach (var row in rows)
            {
                row.PortraitLookupUtc = stampedAt;

                if (row.Mbid is { } mbid && found.TryGetValue(mbid, out var picture))
                {
                    row.PortraitUrl = picture.AbsoluteUri;
                    counts.ArtistsPictured++;
                }
            }

            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        return new PictureBatch(page.Count);
    }

    /// <summary>How many artists a batch claimed.</summary>
    /// <remarks>
    /// Which sources have given up travels beside this in a set the caller owns,
    /// rather than living in a field, because it is state for one run and this
    /// service outlives a run. A source that has failed once is not asked again
    /// for the rest of the pass: every remaining batch would fail identically,
    /// and a dozen more requests to be told so is the traffic pattern this
    /// codebase's provider notes are about. <b>It is per source</b> — Qobuz
    /// being down must not stop Deezer being asked, which is the whole point of
    /// there being four of them.
    /// </remarks>
    private readonly record struct PictureBatch(int Claimed);

    /// <summary>
    /// Artists nobody has looked for a Wikipedia article about, or found none
    /// for a week ago — whose gap Apple Music Classical may have filled since,
    /// which Wikipedia's article replaces (ADR 0019).
    /// </summary>
    private static System.Linq.Expressions.Expression<Func<Artist, bool>> UnreadArtist(
        DateTimeOffset cutoff) =>
        artist => artist.Mbid != null
            && (artist.BiographyLookupUtc == null
                || ((artist.BiographyText == null || artist.BiographyUrl!.StartsWith(ClassicalBiographyPrefix))
                    && artist.BiographyLookupUtc < cutoff));

    /// <summary>Where an Apple Music Classical biography is credited to, which is how one is told from Wikipedia's.</summary>
    internal static readonly string ClassicalBiographyPrefix = AppleMusicOptions.ClassicalServer.AbsoluteUri;

    /// <summary>Who a stored biography is credited to, by where it links.</summary>
    public static string BiographySource(string? url) =>
        url is not null && url.StartsWith(ClassicalBiographyPrefix, StringComparison.Ordinal) ? "Apple Music Classical" : "Wikipedia";

    /// <summary>
    /// Albums the library holds that nobody has looked for an article about.
    /// </summary>
    /// <remarks>
    /// Held only: the discography browse mints every record an artist ever made,
    /// and an article about one nobody owns has no page to appear on.
    /// </remarks>
    private static readonly System.Linq.Expressions.Expression<Func<ReleaseGroup, bool>> UnreadAlbum =
        group => group.ReviewLookupUtc == null
            && group.Mbid != null
            && group.Files.Any();

    /// <summary>
    /// Artists a release is billed to that nobody has looked for a banner of, or
    /// found none for a week ago.
    /// </summary>
    /// <remarks>
    /// Billed on a release rather than every artist, because this source costs
    /// a request each and a banner only shows on a page somebody opens — which
    /// is an album artist's, not a session player's. Keyed on the billing so the
    /// count is one query: an artist billed later joins the worklist then.
    /// </remarks>
    private static System.Linq.Expressions.Expression<Func<Artist, bool>> UnbanneredArtist(
        DateTimeOffset cutoff) =>
        artist => artist.Mbid != null
            && (artist.BannerLookupUtc == null
                || (artist.BannerUrl == null && artist.BannerLookupUtc < cutoff))
            && artist.Credits.Any(credit => credit.ReleaseId != null);

    /// <summary>Banners asked per batch: small, because each is a request and a failure ends the stage.</summary>
    private const int BannerBatchSize = 25;

    /// <summary>
    /// The most articles asked per batch, for the banners' reason.
    /// </summary>
    /// <remarks>
    /// This was the portrait batch size, 250, back when Wikipedia answered
    /// about twenty articles at a time. A whole article is one request each
    /// (<see cref="WikipediaArticles"/> says why), so at that size a batch is
    /// four minutes of requests reporting no progress, and an outage at the end
    /// of one discards every answer in it unstamped.
    ///
    /// <b>A ceiling over the configured size, never a replacement for it.</b>
    /// Hardcoding this would put the article stages out of reach of the one
    /// thing that tests batching: a test lowers <c>BatchSize</c> to 2 to get
    /// two batches out of three rows, and a fixed 25 silently makes that one
    /// batch. The sibling picture test says what that costs — a pipeline bug
    /// every one- and two-item test sails past cost this codebase twenty-five
    /// minutes of a live run.
    /// </remarks>
    private const int MaxArticleBatchSize = 25;

    /// <summary>Articles asked per batch: the configured size, capped.</summary>
    private int ArticleBatchSize =>
        Math.Min(Math.Max(portraitOptions.Value.BatchSize, 1), MaxArticleBatchSize);

    /// <summary>
    /// One stage whose unit is a batch, drained until a claim comes back empty.
    /// </summary>
    /// <remarks>
    /// <see cref="PicturesAsync"/>'s shape: a batch either stamps every row it
    /// claimed or throws, so the loop cannot re-claim a page forever; and a
    /// throw ends the stage without stamping, because an outage means nothing
    /// is known about anyone in the batch.
    /// </remarks>
    private async Task BatchesAsync(
        string label,
        Func<CancellationToken, Task<int>> batch,
        Tally counts,
        string jobId,
        int pending,
        CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            int claimed;

            try
            {
                claimed = await batch(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
#pragma warning disable CA1031 // The backstop: a failed batch ends this stage, never the pass.
            catch (Exception cause)
#pragma warning restore CA1031
            {
                counts.Failed++;
                Log.BatchStageEnded(logger, label, cause.Message);
                return;
            }

            if (claimed == 0) return;

            counts.Examined += claimed;

            await Report(jobId, counts.Examined, pending, label, "running").ConfigureAwait(false);
        }
    }

    private async Task<int> BiographiesAsync(int size, CancellationToken cancellationToken)
    {
        List<PendingArtist> page;

        var claim = scopeFactory.CreateAsyncScope();
        await using (claim.ConfigureAwait(false))
        {
            var db = claim.ServiceProvider.GetRequiredService<FonotecaDbContext>();

            page = await db.Artists
                .AsNoTracking()
                .Where(UnreadArtist(NothingFoundCutoff))
                .OrderBy(artist => artist.Id)
                .Select(artist => new PendingArtist(artist.Id, artist.Name, artist.Mbid!.Value))
                .Take(Math.Max(size, 1))
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
        }

        if (page.Count == 0) return 0;

        var found = await encyclopedia
            .ArtistsAsync([.. page.Select(artist => artist.Mbid)], cancellationToken)
            .ConfigureAwait(false);

        var stampedAt = StoreTime.ToStorePrecision(clock.UtcNow);

        var save = scopeFactory.CreateAsyncScope();
        await using (save.ConfigureAwait(false))
        {
            var db = save.ServiceProvider.GetRequiredService<FonotecaDbContext>();

            var ids = page.Select(artist => artist.Id).ToList();

            var rows = await db.Artists
                .Where(artist => ids.Contains(artist.Id))
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);

            foreach (var row in rows)
            {
                row.BiographyLookupUtc = stampedAt;

                if (found.TryGetValue(row.Mbid!.Value, out var article))
                {
                    row.BiographyText = article.Text;
                    row.BiographyUrl = article.Url.AbsoluteUri;
                }
            }

            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        return page.Count;
    }

    private async Task<int> ReviewsAsync(int size, CancellationToken cancellationToken)
    {
        List<(ReleaseGroupId Id, Mbid Mbid)> page;

        var claim = scopeFactory.CreateAsyncScope();
        await using (claim.ConfigureAwait(false))
        {
            var db = claim.ServiceProvider.GetRequiredService<FonotecaDbContext>();

            page = (await db.ReleaseGroups
                .AsNoTracking()
                .Where(UnreadAlbum)
                .OrderBy(group => group.Id)
                .Select(group => new { group.Id, Mbid = group.Mbid!.Value })
                .Take(Math.Max(size, 1))
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false))
                .ConvertAll(group => (group.Id, group.Mbid));
        }

        if (page.Count == 0) return 0;

        var found = await encyclopedia
            .ReleaseGroupsAsync([.. page.Select(group => group.Mbid)], cancellationToken)
            .ConfigureAwait(false);

        var stampedAt = StoreTime.ToStorePrecision(clock.UtcNow);

        var save = scopeFactory.CreateAsyncScope();
        await using (save.ConfigureAwait(false))
        {
            var db = save.ServiceProvider.GetRequiredService<FonotecaDbContext>();

            var ids = page.Select(group => group.Id).ToList();

            var rows = await db.ReleaseGroups
                .Where(group => ids.Contains(group.Id))
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);

            foreach (var row in rows)
            {
                row.ReviewLookupUtc = stampedAt;

                if (found.TryGetValue(row.Mbid!.Value, out var article))
                {
                    row.ReviewText = article.Text;
                    row.ReviewUrl = article.Url.AbsoluteUri;
                }
            }

            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        return page.Count;
    }

    private async Task<int> GenreDescriptionsAsync(int size, CancellationToken cancellationToken)
    {
        List<KeyValuePair<string, string>> page;

        var claim = scopeFactory.CreateAsyncScope();
        await using (claim.ConfigureAwait(false))
        {
            var db = claim.ServiceProvider.GetRequiredService<FonotecaDbContext>();

            page = [.. (await UnaskedGenresAsync(db, cancellationToken).ConfigureAwait(false)).Take(Math.Max(size, 1))];
        }

        if (page.Count == 0) return 0;

        var found = await encyclopedia
            .LeadsAsync([.. page.Select(genre => genre.Value)], cancellationToken)
            .ConfigureAwait(false);

        var stampedAt = StoreTime.ToStorePrecision(clock.UtcNow);

        var save = scopeFactory.CreateAsyncScope();
        await using (save.ConfigureAwait(false))
        {
            var db = save.ServiceProvider.GetRequiredService<FonotecaDbContext>();

            var names = page.Select(genre => genre.Key).ToList();

            var rows = await db.GenreDescriptions
                .Where(row => names.Contains(row.Genre))
                .ToDictionaryAsync(row => row.Genre, StringComparer.Ordinal, cancellationToken)
                .ConfigureAwait(false);

            foreach (var (genre, title) in page)
            {
                if (!rows.TryGetValue(genre, out var row))
                {
                    row = new GenreDescription { Genre = genre, Title = title, LookupUtc = stampedAt };
                    db.GenreDescriptions.Add(row);
                }

                var article = found.GetValueOrDefault(title);

                row.Title = title;
                row.Text = article?.Text;
                row.Url = article?.Url.AbsoluteUri;
                row.LookupUtc = stampedAt;
            }

            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        return page.Count;
    }

    /// <summary>
    /// The genres getGenres lists that have no description asked for yet.
    /// </summary>
    /// <remarks>
    /// A hundred-odd genres at most, so the rule runs here rather than in SQL;
    /// what the songs carry is read as the distinct pairs of genre lists a file
    /// takes them from, a few hundred rows however large the library.
    /// </remarks>
    private async Task<IReadOnlyList<KeyValuePair<string, string>>> UnaskedGenresAsync(
        FonotecaDbContext db,
        CancellationToken cancellationToken)
    {
        var stated = await db.MediaFiles
            .AsNoTracking()
            .Select(file => new
            {
                Album = file.ReleaseGroup != null ? file.ReleaseGroup.Genres : null,
                Recording = file.Recording != null ? file.Recording.Genres : null,
            })
            .Distinct()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var asked = await db.GenreDescriptions.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false);

        return GenreArticles.Unasked(
            stated.SelectMany(pair => FileGenres.Of(pair.Album, pair.Recording)),
            asked,
            NothingFoundCutoff);
    }

    private async Task<int> BannersAsync(int size, CancellationToken cancellationToken)
    {
        List<PendingArtist> page;

        var claim = scopeFactory.CreateAsyncScope();
        await using (claim.ConfigureAwait(false))
        {
            var db = claim.ServiceProvider.GetRequiredService<FonotecaDbContext>();

            page = await db.Artists
                .AsNoTracking()
                .Where(UnbanneredArtist(NothingFoundCutoff))
                .OrderBy(artist => artist.Id)
                .Select(artist => new PendingArtist(artist.Id, artist.Name, artist.Mbid!.Value))
                .Take(size)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
        }

        if (page.Count == 0) return 0;

        var found = await banners
            .FindAsync([.. page.Select(artist => artist.Mbid)], cancellationToken)
            .ConfigureAwait(false);

        var stampedAt = StoreTime.ToStorePrecision(clock.UtcNow);

        var save = scopeFactory.CreateAsyncScope();
        await using (save.ConfigureAwait(false))
        {
            var db = save.ServiceProvider.GetRequiredService<FonotecaDbContext>();

            var ids = page.Select(artist => artist.Id).ToList();

            var rows = await db.Artists
                .Where(artist => ids.Contains(artist.Id))
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);

            foreach (var row in rows)
            {
                row.BannerLookupUtc = stampedAt;

                if (found.TryGetValue(row.Mbid!.Value, out var banner))
                {
                    row.BannerUrl = banner.AbsoluteUri;
                }
            }

            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        return page.Count;
    }

    /// <summary>Sleeves asked for per batch: one archive listing and one download each.</summary>
    private const int CoverBatchSize = 10;

    /// <summary>Sleeves in a row that may go unanswered before it is taken for an outage.</summary>
    private const int CoverFailuresInARow = 3;

    /// <summary>One run of the cover stage: the releases it could not get an answer for, and the current streak.</summary>
    private sealed class CoverRun
    {
        public HashSet<ReleaseId> Unanswered { get; } = [];

        public int InARow { get; set; }
    }

    /// <summary>When a stored "neither source has one" stops being believed, as on the album page.</summary>
    private DateTimeOffset CoverCutoff => clock.UtcNow - CatalogueEndpoints.CoverRetryAfter;

    /// <summary>
    /// Releases a file is filed under whose sleeve nobody has asked for, or
    /// found none of a week ago.
    /// </summary>
    /// <remarks>
    /// The tag write draws a filed file's sleeve from its own release, so these
    /// are asked by the release, not the album.
    /// </remarks>
    private static IQueryable<Release> UncoveredReleases(FonotecaDbContext db, DateTimeOffset cutoff) =>
        db.Releases.Where(release => db.MediaFiles.Any(file => file.ReleaseId == release.Id)
            && !db.ReleaseCovers.Any(cover => cover.ReleaseId == release.Id
                && (cover.Bytes != null || cover.SavedUtc >= cutoff)));

    /// <summary>
    /// Held albums no file is filed under an edition of, with no edition's
    /// sleeve asked for, or found none of a week ago.
    /// </summary>
    /// <remarks>
    /// Such a file's sleeve is its album's display edition's, chosen in
    /// <see cref="CoversAsync"/> as the album page chooses it. Any edition's
    /// answer takes the album off this list, so asking the display edition
    /// always does; the cost is a week's wait where another edition was asked
    /// while it was the one shown.
    /// </remarks>
    private static IQueryable<ReleaseGroup> UncoveredAlbums(FonotecaDbContext db, DateTimeOffset cutoff) =>
        db.ReleaseGroups.Where(group => group.Files.Any()
            && !group.Files.Any(file => file.ReleaseId != null)
            && db.Releases.Any(release => release.ReleaseGroupId == group.Id)
            && !db.ReleaseCovers.Any(cover => (cover.Bytes != null || cover.SavedUtc >= cutoff)
                && db.Releases.Any(release => release.Id == cover.ReleaseId && release.ReleaseGroupId == group.Id)));

    /// <summary>
    /// Asks for one batch of sleeves, as the album page's first view would, and
    /// stores each answer as it comes.
    /// </summary>
    /// <remarks>
    /// <b>The page's own path</b> (<see cref="CatalogueEndpoints.AskForCoverAsync"/>):
    /// the archive, then the shop, and "neither" stored for a week, so the shop
    /// is asked at most once a week per album that has no sleeve anywhere.
    ///
    /// <see cref="LyricsAsync"/>'s rule for one that gets no answer: skipped
    /// for the rest of the run and never stored, and
    /// <see cref="CoverFailuresInARow"/> in a row is an outage, which ends the
    /// stage. Without the skip, a front the archive lists and will not serve
    /// ended the stage there on every run, and nothing after it was asked.
    /// </remarks>
    /// <returns>How many were asked; zero ends the stage.</returns>
    private async Task<int> CoversAsync(int size, CoverRun run, CancellationToken cancellationToken)
    {
        List<ReleaseId> asks;

        var claim = scopeFactory.CreateAsyncScope();
        await using (claim.ConfigureAwait(false))
        {
            var db = claim.ServiceProvider.GetRequiredService<FonotecaDbContext>();
            var skipped = run.Unanswered.ToList();

            asks = await UncoveredReleases(db, CoverCutoff)
                .AsNoTracking()
                .Where(release => !skipped.Contains(release.Id))
                .OrderBy(release => release.Id)
                .Select(release => release.Id)
                .Take(size)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);

            if (asks.Count < size)
            {
                // An album whose display edition went unanswered is claimed
                // again, so the page is longer by those.
                var albums = await UncoveredAlbums(db, CoverCutoff)
                    .AsNoTracking()
                    .OrderBy(group => group.Id)
                    .Select(group => group.Id)
                    .Take(size - asks.Count + skipped.Count)
                    .ToListAsync(cancellationToken)
                    .ConfigureAwait(false);

                var editions = await CatalogueEndpoints.EditionFactsAsync(db, albums, cancellationToken)
                    .ConfigureAwait(false);

                asks.AddRange(albums
                    .Select(album => CatalogueEndpoints.DisplayEdition(editions[album])?.Id)
                    .OfType<ReleaseId>()
                    .Where(release => !run.Unanswered.Contains(release))
                    .Take(size - asks.Count));
            }
        }

        foreach (var release in asks)
        {
            var save = scopeFactory.CreateAsyncScope();
            await using (save.ConfigureAwait(false))
            {
                var db = save.ServiceProvider.GetRequiredService<FonotecaDbContext>();

                try
                {
                    await CatalogueEndpoints.AskForCoverAsync(db, archive, shopCovers, release, clock, cancellationToken)
                        .ConfigureAwait(false);
                }
                catch (ProviderException cause)
                {
                    // Either kind, as on the album page: a shop credential
                    // refused is as unanswered as an archive that is down.
                    run.Unanswered.Add(release);
                    Log.CoverUnanswered(logger, release.Value, cause.Message);

                    if (++run.InARow >= CoverFailuresInARow) throw;

                    continue;
                }

                run.InARow = 0;
            }
        }

        return asks.Count;
    }

    /// <summary>Albums asked about per batch: few, because one can be minutes of downloads and a failure ends the stage.</summary>
    private const int MotionBatchSize = 5;

    /// <summary>
    /// Albums the library holds whose motion artwork nobody has looked for, or
    /// found none of a week ago.
    /// </summary>
    /// <remarks>
    /// <b>A query rather than an expression</b>, because the stamp is a row in
    /// another table rather than a column on the album, and an expression over
    /// <see cref="ReleaseGroup"/> cannot reach it. Held only, as the articles
    /// are: a video of a record nobody owns has no folder to be written into.
    /// </remarks>
    private static IQueryable<ReleaseGroup> UnanimatedAlbums(FonotecaDbContext db, DateTimeOffset cutoff) =>
        db.ReleaseGroups.Where(group => group.Files.Any()
            && !db.AlbumMotions.Any(motion => motion.ReleaseGroupId == group.Id
                && (motion.Square != null || motion.SavedUtc >= cutoff)));

    /// <summary>
    /// Asks the shop for one batch of albums' motion artwork, writing each answer as it comes.
    /// </summary>
    /// <remarks>
    /// The albums are asked about as <see cref="AlbumAsksAsync"/> describes them.
    ///
    /// <b>Saved one album at a time</b>, so an outage part way through a batch
    /// keeps what was answered before it; the throw then ends the stage with the
    /// rest unstamped, because nothing is known about them. A row that already
    /// holds a video is never claimed, so the upsert below only ever replaces a
    /// stamp.
    /// </remarks>
    private async Task<int> MotionAsync(int size, Tally counts, CancellationToken cancellationToken)
    {
        List<AlbumAsk> asks;

        var claim = scopeFactory.CreateAsyncScope();
        await using (claim.ConfigureAwait(false))
        {
            var db = claim.ServiceProvider.GetRequiredService<FonotecaDbContext>();

            asks = await AlbumAsksAsync(
                    db,
                    UnanimatedAlbums(db, NothingFoundCutoff).OrderBy(group => group.Id),
                    size,
                    cancellationToken)
                .ConfigureAwait(false);
        }

        foreach (var ask in asks)
        {
            var found = await motions.FindAsync(ask.Album, cancellationToken).ConfigureAwait(false);

            var save = scopeFactory.CreateAsyncScope();
            await using (save.ConfigureAwait(false))
            {
                var db = save.ServiceProvider.GetRequiredService<FonotecaDbContext>();
                var id = ask.Id;

                var row = await db.AlbumMotions
                    .FirstOrDefaultAsync(motion => motion.ReleaseGroupId == id, cancellationToken)
                    .ConfigureAwait(false);

                if (row is null)
                {
                    row = new AlbumMotion { ReleaseGroupId = id, SavedUtc = default };
                    db.AlbumMotions.Add(row);
                }

                row.Square = found?.Square;
                row.AppleAlbumId = found?.AlbumId;
                row.Storefront = found?.Storefront;
                row.MatchedBy = found?.MatchedBy;
                row.SavedUtc = StoreTime.ToStorePrecision(clock.UtcNow);

                await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            }

            if (found is not null) counts.AlbumsAnimated++;
        }

        return asks.Count;
    }

    /// <summary>Albums asked about per batch: few, for the motion stage's reason.</summary>
    private const int ShopGenresBatchSize = 5;

    /// <summary>
    /// Held albums MusicBrainz has no genre for, on the album or on any of its
    /// recordings, that no shop has been asked about, or that none had a genre
    /// for a week ago (ADR 0020).
    /// </summary>
    /// <remarks>
    /// MusicBrainz is asked first: an album it describes waits for the album
    /// genre stage's answer, so a shop never fills what MusicBrainz would. An
    /// album with no MBID, a download filed as the shop sold it, has nobody
    /// else to ask. One a shop answered has genres and leaves the worklist.
    /// </remarks>
    private static System.Linq.Expressions.Expression<Func<ReleaseGroup, bool>> UngenredShopAlbum(
        DateTimeOffset cutoff) =>
        group => group.Genres == null
            && (group.Mbid == null || group.GenresLookupUtc != null)
            && group.Files.Any()
            && !group.Files.Any(file => file.Recording != null && file.Recording.Genres != null)
            && (group.ShopGenresLookupUtc == null || group.ShopGenresLookupUtc < cutoff);

    /// <summary>
    /// Takes a shop's genres off every album one of whose recordings
    /// MusicBrainz has since given genres, so every reader takes those instead.
    /// </summary>
    /// <remarks>
    /// <see cref="FileGenres"/> prefers an album's genres to a recording's, so
    /// a shop's answer left in place would outrank MusicBrainz's. The stamp
    /// stays: the shop was asked, and the album is off the worklist anyway.
    /// </remarks>
    private async Task ForgetShopGenresAsync(CancellationToken cancellationToken)
    {
        var scope = scopeFactory.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            var db = scope.ServiceProvider.GetRequiredService<FonotecaDbContext>();

            await db.ReleaseGroups
                .Where(group => group.GenresSource != null
                    && group.GenresSource != GenreSources.Person
                    && group.GenresSource != GenreSources.Agent
                    && group.Files.Any(file => file.Recording != null && file.Recording.Genres != null))
                .ExecuteUpdateAsync(
                    update => update
                        .SetProperty(group => group.Genres, (string?)null)
                        .SetProperty(group => group.GenresSource, (string?)null),
                    cancellationToken)
                .ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Asks the shops for one batch of albums' genres, writing each answer as it comes.
    /// </summary>
    /// <remarks>
    /// The albums are asked about as <see cref="AlbumAsksAsync"/> describes
    /// them, and saved one at a time, as the motion stage saves — a throw is an
    /// outage, and ends the stage with the rest unstamped.
    /// </remarks>
    private async Task<int> ShopGenresAsync(int size, CancellationToken cancellationToken)
    {
        List<AlbumAsk> asks;

        var claim = scopeFactory.CreateAsyncScope();
        await using (claim.ConfigureAwait(false))
        {
            var db = claim.ServiceProvider.GetRequiredService<FonotecaDbContext>();

            asks = await AlbumAsksAsync(
                    db,
                    db.ReleaseGroups.Where(UngenredShopAlbum(NothingFoundCutoff)).OrderBy(group => group.Id),
                    size,
                    cancellationToken)
                .ConfigureAwait(false);
        }

        foreach (var ask in asks)
        {
            var found = await albumGenres.FindAsync(ask.Album, cancellationToken).ConfigureAwait(false);

            var save = scopeFactory.CreateAsyncScope();
            await using (save.ConfigureAwait(false))
            {
                var db = save.ServiceProvider.GetRequiredService<FonotecaDbContext>();
                var id = ask.Id;

                var group = await db.ReleaseGroups
                    .FirstAsync(row => row.Id == id, cancellationToken)
                    .ConfigureAwait(false);

                group.ShopGenresLookupUtc = StoreTime.ToStorePrecision(clock.UtcNow);

                if (found is not null)
                {
                    group.Genres = Joined(found.Genres);
                    group.GenresSource = found.Source;
                }

                await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            }
        }

        return asks.Count;
    }

    /// <summary>Albums asked about per batch: few, for the motion stage's reason.</summary>
    private const int ClassicalBatchSize = 5;

    /// <summary>One run of the classical stage: the composers whose biography it has asked for.</summary>
    private sealed class ClassicalRun
    {
        public HashSet<string> Asked { get; } = new(StringComparer.Ordinal);
    }

    /// <summary>
    /// Held albums tagged classical that nobody has asked Apple Music Classical
    /// about, or that it carried no record of a week ago (ADR 0019).
    /// </summary>
    /// <remarks>
    /// <b>Every such album, not only those MusicBrainz left a gap in</b>: the
    /// composers' biographies come off the same pages. And the loose genre
    /// test, crossover included, since Apple answers a record it does not
    /// carry with a 404 — a request a week. A record it carries is never asked
    /// again.
    /// </remarks>
    private static System.Linq.Expressions.Expression<Func<ReleaseGroup, bool>> UnaskedClassicalAlbum(
        DateTimeOffset cutoff) =>
        group => (group.ClassicalLookupUtc == null
                || (group.AppleClassicalAlbumId == null && group.ClassicalLookupUtc < cutoff))
            && group.Files.Any()
            && ((group.Genres != null && group.Genres.Contains("classical"))
                || group.Files.Any(file => file.Recording != null
                    && file.Recording.Genres != null
                    && file.Recording.Genres.Contains("classical")));

    /// <summary>
    /// Asks Apple Music Classical about one batch of albums: their pieces and
    /// performers where MusicBrainz has none, and their composers' biographies
    /// where nobody has one.
    /// </summary>
    /// <remarks>
    /// The albums are asked about as <see cref="AlbumAsksAsync"/> describes
    /// them, and saved one at a time, as the motion stage saves.
    ///
    /// <b>A composer is the one MusicBrainz credits under the printed name</b>
    /// (<see cref="ClassicalCatalogue.Composer"/>); a biography is asked for
    /// only where the composer has none. Wikipedia is asked first, by the
    /// stage before, and again a week on (<see cref="UnreadArtist"/>); its
    /// article replaces Apple's wherever it has one — and an outage there
    /// leaves the composer unstamped, so Wikipedia is asked on the next run.
    /// </remarks>
    private async Task<int> ClassicalAsync(int size, ClassicalRun run, CancellationToken cancellationToken)
    {
        List<AlbumAsk> asks;
        List<KnownComposer> composers;

        var claim = scopeFactory.CreateAsyncScope();
        await using (claim.ConfigureAwait(false))
        {
            var db = claim.ServiceProvider.GetRequiredService<FonotecaDbContext>();

            asks = await AlbumAsksAsync(
                    db,
                    db.ReleaseGroups.Where(UnaskedClassicalAlbum(NothingFoundCutoff)).OrderBy(group => group.Id),
                    size,
                    cancellationToken)
                .ConfigureAwait(false);

            composers = asks.Count == 0 ? [] : await KnownComposersAsync(db, cancellationToken).ConfigureAwait(false);
        }

        foreach (var ask in asks)
        {
            var found = await classical.FindAsync(ask.Album, cancellationToken).ConfigureAwait(false);

            var save = scopeFactory.CreateAsyncScope();
            await using (save.ConfigureAwait(false))
            {
                var db = save.ServiceProvider.GetRequiredService<FonotecaDbContext>();
                var id = ask.Id;

                var group = await db.ReleaseGroups
                    .FirstAsync(row => row.Id == id, cancellationToken)
                    .ConfigureAwait(false);

                if (found is not null)
                {
                    await new CatalogueWriter(db, new HashSet<Mbid>(), clock)
                        .ApplyClassicalAsync(id, found, composers, cancellationToken)
                        .ConfigureAwait(false);

                    await ClassicalBiographiesAsync(db, found, composers, run, cancellationToken).ConfigureAwait(false);
                }

                group.ClassicalLookupUtc = StoreTime.ToStorePrecision(clock.UtcNow);
                group.AppleClassicalAlbumId = found?.AlbumId;

                await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            }
        }

        return asks.Count;
    }

    /// <summary>The artists MusicBrainz credits as a composer, under their printed names and their own.</summary>
    private static async Task<List<KnownComposer>> KnownComposersAsync(FonotecaDbContext db, CancellationToken cancellationToken)
    {
        var credited = await db.Contributions
            .AsNoTracking()
            .Where(c => c.Type == "composer" && c.ArtistMbid != null && c.Source == null)
            .Select(c => new { c.ArtistMbid, c.Name })
            .Distinct()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        credited.RemoveAll(c => CatalogueEndpoints.Nobody.Contains(c.ArtistMbid!.Value));

        var mbids = credited.Select(c => c.ArtistMbid).Distinct().ToList();

        var artists = await db.Artists
            .AsNoTracking()
            .Where(a => mbids.Contains(a.Mbid))
            .Select(a => new { a.Mbid, a.Name, a.LatinName })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return
        [
            .. credited.Select(c => new KnownComposer(c.ArtistMbid!.Value, c.Name, null)),
            .. artists.Select(a => new KnownComposer(a.Mbid!.Value, a.Name, a.LatinName)),
        ];
    }

    /// <summary>Apple's biography for each composer on the album whom nobody has one for.</summary>
    private async Task ClassicalBiographiesAsync(
        FonotecaDbContext db,
        ClassicalAlbum found,
        IReadOnlyList<KnownComposer> composers,
        ClassicalRun run,
        CancellationToken cancellationToken)
    {
        var printed = found.Tracks
            .Select(track => track.Work)
            .OfType<ClassicalWork>()
            .SelectMany(work => work.Composers)
            .DistinctBy(composer => composer.Id, StringComparer.Ordinal)
            .Where(composer => !run.Asked.Contains(composer.Id))
            .Select(composer => (composer.Id, Mbid: ClassicalCatalogue.Composer(composer.Name, composers)))
            .Where(composer => composer.Mbid is not null)
            .ToList();

        if (printed.Count == 0) return;

        var mbids = printed.Select(composer => composer.Mbid).ToList();

        var gaps = (await db.Artists
                .Where(a => mbids.Contains(a.Mbid) && a.BiographyText == null)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false))
            .ToDictionary(a => a.Mbid!.Value);

        foreach (var (apple, mbid) in printed)
        {
            if (!gaps.TryGetValue(mbid!.Value, out var artist) || !run.Asked.Add(apple)) continue;

            if (await classical.BiographyAsync(apple, cancellationToken).ConfigureAwait(false) is { } biography)
            {
                artist.BiographyText = biography.Text;
                artist.BiographyUrl = biography.Url.AbsoluteUri;
            }
        }
    }

    /// <summary>One album to ask a source about.</summary>
    /// <param name="Editions">Its editions with a MusicBrainz id, the display edition first.</param>
    private sealed record AlbumAsk(ReleaseGroupId Id, AlbumToFind Album, IReadOnlyList<Mbid> Editions);

    /// <summary>The first <paramref name="size"/> albums of an ordered worklist, described for a source.</summary>
    /// <remarks>
    /// <b>The album is asked about as its display edition</b> — the title,
    /// year, billing line and barcode the album page shows, which are the ones
    /// the cover is fetched by — with every other edition's barcode alongside.
    /// </remarks>
    private static async Task<List<AlbumAsk>> AlbumAsksAsync(
        FonotecaDbContext db,
        IQueryable<ReleaseGroup> worklist,
        int size,
        CancellationToken cancellationToken)
    {
        var albums = await worklist
            .AsNoTracking()
            .Select(group => new { group.Id, group.Title, group.FirstReleaseYear })
            .Take(size)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        if (albums.Count == 0) return [];

        var page = albums.ConvertAll(album => album.Id);

        var editions = await CatalogueEndpoints.EditionFactsAsync(db, page, cancellationToken)
            .ConfigureAwait(false);

        var keys = page.Select(id => (ReleaseGroupId?)id).ToList();

        var barcodes = (await db.Releases
                .AsNoTracking()
                .Where(release => keys.Contains(release.ReleaseGroupId) && release.Barcode != null)
                .OrderBy(release => release.Id)
                .Select(release => new { release.Id, release.ReleaseGroupId, release.Barcode })
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false))
            .ToLookup(release => release.ReleaseGroupId!.Value);

        return albums.ConvertAll(album =>
        {
            var display = CatalogueEndpoints.DisplayEdition(editions[album.Id]);
            List<CatalogueEndpoints.EditionCredit> billed = display?.Artists ?? [];

            return new AlbumAsk(
                album.Id,
                new AlbumToFind(
                    display?.Title ?? album.Title,
                    CatalogueEndpoints.CreditLine(billed.Select(credit => (credit.CreditedAs ?? credit.Name, credit.JoinPhrase))),
                    [.. billed.Select(credit => credit.CreditedAs ?? credit.Name)],
                    display?.Year ?? album.FirstReleaseYear,
                    barcodes[album.Id].FirstOrDefault(release => release.Id == display?.Id)?.Barcode,
                    [.. barcodes[album.Id].Where(release => release.Id != display?.Id).Select(release => release.Barcode!)]),
                [.. editions[album.Id]
                    .Where(edition => edition.Mbid is not null)
                    .OrderByDescending(edition => edition.Id == display?.Id)
                    .ThenByDescending(edition => edition.HasFiles)
                    .ThenBy(edition => edition.Id.Value)
                    .Select(edition => edition.Mbid!.Value)]);
        });
    }

    /// <summary>Albums asked about per batch: few, for the motion stage's reason.</summary>
    private const int BookletBatchSize = 5;

    /// <summary>Albums in a row that may go unanswered before it is taken for an outage.</summary>
    private const int BookletFailuresInARow = 3;

    /// <summary>One run of the booklet stage: the albums it could not get an answer for, and the current streak.</summary>
    private sealed class BookletRun
    {
        public HashSet<ReleaseGroupId> Unanswered { get; } = [];

        public int InARow { get; set; }
    }

    /// <summary>
    /// Albums the library holds whose booklets nobody has looked for, found
    /// none of a week ago, or got no answer for at all.
    /// <see cref="UnanimatedAlbums"/>'s shape, for its reasons.
    /// </summary>
    private static IQueryable<ReleaseGroup> UnbookletedAlbums(FonotecaDbContext db, DateTimeOffset cutoff) =>
        db.ReleaseGroups.Where(group => group.Files.Any()
            && !db.AlbumBooklets.Any(booklet => booklet.ReleaseGroupId == group.Id
                && booklet.FailedUtc == null
                && (booklet.Files.Any() || booklet.SavedUtc >= cutoff)));

    /// <summary>
    /// Asks the archive and the shop for one batch of albums' booklets, writing each answer as it comes.
    /// </summary>
    /// <remarks>
    /// <see cref="MotionAsync"/>'s rules, but for one. <b>The display edition is
    /// listed first</b> — the pressing the files prove where there is one — so
    /// it keeps the booklet on a tie, and an edition the files sit on comes
    /// before one they do not.
    ///
    /// <b>One album that cannot be answered is skipped, not the end of the
    /// stage.</b> An archive.org node answering 500 for one release every time
    /// was measured here — six of about 150 listings — and an album whose only
    /// edition sits on one ended the stage on every run, at the same album.
    /// Its failure is recorded (<see cref="AlbumBooklet.FailedUtc"/>), never as
    /// "none", and such albums are asked after every album nobody has asked
    /// about, oldest failure first, so a few dead ones cannot stand in front of
    /// new ones (the owner's choice). <see cref="BookletFailuresInARow"/> albums
    /// failing in a row is what an outage looks like, and that ends the stage.
    /// </remarks>
    private async Task<int> BookletsAsync(
        int size,
        BookletRun run,
        Tally counts,
        CancellationToken cancellationToken)
    {
        List<AlbumAsk> asks;

        var claim = scopeFactory.CreateAsyncScope();
        await using (claim.ConfigureAwait(false))
        {
            var db = claim.ServiceProvider.GetRequiredService<FonotecaDbContext>();
            var skipped = run.Unanswered.ToList();

            asks = await AlbumAsksAsync(
                    db,
                    UnbookletedAlbums(db, NothingFoundCutoff)
                        .Where(group => !skipped.Contains(group.Id))
                        .OrderBy(group => db.AlbumBooklets.Any(booklet =>
                            booklet.ReleaseGroupId == group.Id && booklet.FailedUtc != null))
                        .ThenBy(group => db.AlbumBooklets
                            .Where(booklet => booklet.ReleaseGroupId == group.Id)
                            .Select(booklet => booklet.FailedUtc)
                            .FirstOrDefault())
                        .ThenBy(group => group.Id),
                    size,
                    cancellationToken)
                .ConfigureAwait(false);
        }

        foreach (var ask in asks)
        {
            AlbumBookletFound found;

            try
            {
                found = await booklets.FindAsync(ask.Album, ask.Editions, cancellationToken).ConfigureAwait(false);
            }
            catch (ProviderUnavailableException cause)
            {
                run.Unanswered.Add(ask.Id);
                Log.BookletAlbumUnanswered(logger, ask.Album.Title, cause.Message);

                await BookletFailedAsync(ask.Id, cancellationToken).ConfigureAwait(false);

                if (++run.InARow >= BookletFailuresInARow) throw;

                continue;
            }

            run.InARow = 0;

            var save = scopeFactory.CreateAsyncScope();
            await using (save.ConfigureAwait(false))
            {
                var db = save.ServiceProvider.GetRequiredService<FonotecaDbContext>();

                // Only a stamp is ever claimed, so this replaces no files; the
                // delete is for a row a person cleared by hand.
                await db.AlbumBooklets
                    .Where(booklet => booklet.ReleaseGroupId == ask.Id)
                    .ExecuteDeleteAsync(cancellationToken)
                    .ConfigureAwait(false);

                var position = 0;

                db.AlbumBooklets.Add(new AlbumBooklet
                {
                    ReleaseGroupId = ask.Id,
                    ArchiveRelease = found.Edition,
                    QobuzAlbumId = found.QobuzAlbumId,
                    SavedUtc = StoreTime.ToStorePrecision(clock.UtcNow),
                    Files =
                    [
                        .. found.Pages.Select(page => Row(page, AlbumBookletFile.Archive)),
                        .. found.Pdfs.Select(pdf => Row(pdf, AlbumBookletFile.Qobuz)),
                    ],
                });

                await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

                AlbumBookletFile Row(BookletFile file, string source) => new()
                {
                    ReleaseGroupId = ask.Id,
                    Position = ++position,
                    Source = source,
                    SourceId = file.SourceId,
                    MediaType = file.MediaType,
                    Bytes = file.Bytes,
                };
            }

            if (!found.IsEmpty) counts.AlbumsWithBooklets++;
        }

        return asks.Count;
    }

    /// <summary>Records that an album's booklet ask got no answer, keeping any answer it had.</summary>
    private async Task BookletFailedAsync(ReleaseGroupId album, CancellationToken cancellationToken)
    {
        var scope = scopeFactory.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            var db = scope.ServiceProvider.GetRequiredService<FonotecaDbContext>();
            var now = StoreTime.ToStorePrecision(clock.UtcNow);

            var row = await db.AlbumBooklets
                .FirstOrDefaultAsync(booklet => booklet.ReleaseGroupId == album, cancellationToken)
                .ConfigureAwait(false);

            if (row is null)
            {
                db.AlbumBooklets.Add(new AlbumBooklet { ReleaseGroupId = album, SavedUtc = now, FailedUtc = now });
            }
            else
            {
                row.FailedUtc = now;
            }

            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Recordings asked about per batch, which is how often progress is reported.</summary>
    private const int LyricsBatchSize = 25;

    /// <summary>Recordings in a row that may go unanswered before it is taken for an outage.</summary>
    private const int LyricsFailuresInARow = 3;

    /// <summary>One run of the lyrics stage: the recordings it could not get an answer for, and the current streak.</summary>
    private sealed class LyricsRun
    {
        public HashSet<RecordingId> Unanswered { get; } = [];

        public int InARow { get; set; }
    }

    /// <summary>
    /// Held recordings whose words nobody has looked for, or found none of a
    /// week ago. <see cref="UnanimatedAlbums"/>'s shape, for its reasons; an
    /// instrumental is an answer, and is not asked about again.
    /// </summary>
    private static IQueryable<Recording> UnwordedRecordings(FonotecaDbContext db, DateTimeOffset cutoff) =>
        db.Recordings.Where(recording => recording.Files.Any()
            && !db.RecordingLyrics.Any(lyrics => lyrics.RecordingId == recording.Id
                && (lyrics.Synced != null || lyrics.Plain != null || lyrics.Instrumental || lyrics.SavedUtc >= cutoff)));

    /// <summary>
    /// Asks LRCLIB for one batch of recordings' words, writing each answer as it comes.
    /// </summary>
    /// <remarks>
    /// <b>A song is asked about as its first held file has it</b>: that file's
    /// album, and its length as the probe measured it — the audio the times
    /// will be read against — else as fpcalc did, else MusicBrainz's.
    ///
    /// <see cref="BookletsAsync"/>'s rule for one that gets no answer: skipped
    /// for the rest of the run and never stamped, and
    /// <see cref="LyricsFailuresInARow"/> in a row is an outage, which ends
    /// the stage. Unlike a booklet nothing is recorded against it: what fails
    /// at LRCLIB is a busy server, not one song.
    /// </remarks>
    private async Task<int> LyricsAsync(int size, LyricsRun run, Tally counts, CancellationToken cancellationToken)
    {
        List<(RecordingId Id, SongToFind? Song)> asks;

        var claim = scopeFactory.CreateAsyncScope();
        await using (claim.ConfigureAwait(false))
        {
            var db = claim.ServiceProvider.GetRequiredService<FonotecaDbContext>();
            var skipped = run.Unanswered.ToList();

            var page = await UnwordedRecordings(db, NothingFoundCutoff)
                .AsNoTracking()
                .Where(recording => !skipped.Contains(recording.Id))
                .OrderBy(recording => recording.Id)
                .Select(recording => new
                {
                    recording.Id,
                    recording.Title,
                    recording.Duration,
                    Credits = recording.Credits
                        .OrderBy(credit => credit.Position)
                        .Select(credit => new { Name = credit.CreditedAs ?? credit.Artist!.LatinName ?? credit.Artist!.Name, credit.JoinPhrase })
                        .ToList(),
                    File = recording.Files
                        .OrderBy(file => file.Id)
                        .Select(file => new
                        {
                            Album = file.Release != null ? file.Release.Title : file.ReleaseGroup!.Title,
                            Measured = file.Quality!.Duration,
                            file.FingerprintDuration,
                        })
                        .FirstOrDefault(),
                })
                .Take(Math.Max(size, 1))
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);

            asks = page.ConvertAll(recording =>
            {
                var line = CatalogueEndpoints.CreditLine(recording.Credits.Select(credit => (credit.Name, credit.JoinPhrase)));
                var length = recording.File?.Measured ?? recording.File?.FingerprintDuration ?? recording.Duration;

                // Nothing to ask by: answered as a song LRCLIB cannot hold.
                SongToFind? song = line is null || length is null
                    ? null
                    : new SongToFind(
                        recording.Title,
                        line,
                        recording.Credits.Count > 1 ? recording.Credits[0].Name : null,
                        recording.File?.Album,
                        length.Value);

                return (recording.Id, song);
            });
        }

        foreach (var (id, song) in asks)
        {
            SongLyricsFound? found = null;

            if (song is not null)
            {
                try
                {
                    found = await lyrics.FindAsync(song, cancellationToken).ConfigureAwait(false);
                }
                catch (ProviderUnavailableException cause)
                {
                    run.Unanswered.Add(id);
                    Log.LyricsUnanswered(logger, song.Title, cause.Message);

                    if (++run.InARow >= LyricsFailuresInARow) throw;

                    continue;
                }

                run.InARow = 0;
            }

            var save = scopeFactory.CreateAsyncScope();
            await using (save.ConfigureAwait(false))
            {
                var db = save.ServiceProvider.GetRequiredService<FonotecaDbContext>();

                var row = await db.RecordingLyrics
                    .FirstOrDefaultAsync(words => words.RecordingId == id, cancellationToken)
                    .ConfigureAwait(false);

                if (row is null)
                {
                    row = new RecordingLyrics { RecordingId = id, SavedUtc = default };
                    db.RecordingLyrics.Add(row);
                }

                row.Synced = found?.Synced;
                row.Plain = found?.Plain;
                row.Instrumental = found?.Instrumental ?? false;
                row.LrclibId = found?.Id;
                row.MatchedBy = found?.MatchedBy;
                row.SavedUtc = StoreTime.ToStorePrecision(clock.UtcNow);

                await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            }

            if (found is not null) counts.RecordingsWithLyrics++;
        }

        return asks.Count;
    }

    /// <summary>
    /// The per-artist picture sources, best first.
    /// </summary>
    /// <remarks>
    /// <b>The order is a claim about what kind of picture comes back.</b> Both
    /// cost one request per artist.
    ///
    /// The rule this codebase now holds is that <b>an album sleeve is never an
    /// artist's picture</b> — it was the fallback once and it read backwards on
    /// the page, because the artists reaching a fallback are very nearly the
    /// artists who are not on the front of their own records. Dropping the
    /// catalogue-derived fallback does not finish that job: <b>a source can hand
    /// back a sleeve too</b>, and one of these routinely does.
    ///
    /// <list type="bullet">
    /// <item><b>Qobuz</b> is the press photograph on their own artist page.
    /// Rationed at 600 an hour, shared with downloading, and asked first because
    /// it is the one measured against this library.</item>
    /// <item><b>TheAudioDB</b> keeps artist thumbnails in a different field from
    /// album art, so <c>strArtistThumb</c> is a photograph of somebody by
    /// construction. It is looked up by MusicBrainz id, so it also cannot be
    /// wrong about <i>who</i> — and it is the only source that reaches an artist
    /// whose name is not written in Latin script.</item>
    /// </list>
    ///
    /// <b>A wider source was measured and left out, which is the part worth
    /// keeping.</b> Deezer's search API is open and answers for 30 of the 40
    /// album artists Qobuz cannot place, against TheAudioDB's 16 — and
    /// inspected one by one, <b>16 of those 20 pictures were album covers</b>,
    /// because its artist image is whatever the label supplied. It filled the
    /// grid and filled it with sleeves. Coverage is not the thing being
    /// maximised here.
    ///
    /// Wikidata is in neither list — it runs over the whole batch first and is
    /// what these upgrade <i>from</i>.
    /// </remarks>
    private IEnumerable<(string Name, IArtistPortraits Source)> PictureSources =>
    [
        (QobuzPortraits.ProviderName, pressPhotos),
        (AudioDbPortraits.ProviderName, audioDbPhotos),
    ];

    /// <summary>
    /// The shops that can say what an artist released, in the order they are asked.
    /// </summary>
    /// <remarks>
    /// <b>MusicBrainz is a volunteer catalogue and it is late.</b> A record
    /// reaches it when an editor adds it; a shop lists it the day it goes on
    /// sale. Since monitoring is defined as "turned up after you followed them",
    /// the window these sources cover is exactly the one that matters.
    ///
    /// Ordered, and the order is a decision rather than a registration accident —
    /// the same reasoning as <see cref="PictureSources"/>. Qobuz first because it
    /// is the one that can also <i>sell</i> the record: a gap it names is
    /// actionable in one click, where a gap only a free source knows about is a
    /// lead. A second entry costs one line here.
    /// </remarks>
    private IEnumerable<(string Name, IReleaseDiscovery Source)> ReleaseSources =>
    [
        (QobuzReleaseDiscovery.ProviderName, qobuzReleases),
    ];

    /// <summary>
    /// The better picture, from the first preferred source that has one.
    /// </summary>
    /// <remarks>
    /// <b>Each source is asked only about the artists still without an
    /// answer</b>, so the second costs a request only for the gaps the first
    /// left. On this library that is 326 Qobuz requests and then about 40.
    ///
    /// <b>A preferred source is allowed to fail without taking the others with
    /// it.</b> Written as a plain await, a Qobuz outage — an expired
    /// subscription, a rotated token, or their unofficial API changing, which it
    /// does without warning — discarded the whole batch and ended the stage. So
    /// the failure of the source that makes pictures <i>better</i> meant no
    /// artist got a picture <i>at all</i>, which is the exact opposite of what a
    /// preferred source is for. Now it means the next source answers, and
    /// failing that, the fallback's picture stands.
    ///
    /// <b>A source that fails once is not asked again this run.</b> Every
    /// remaining batch would fail identically; <paramref name="down"/> is how
    /// that is remembered, and it is per source rather than a single flag
    /// precisely so one dead service does not silence the others.
    ///
    /// The artists a dead source would have improved are still stamped, with
    /// whatever a live one or the fallback found. That is a deliberate trade and
    /// it is the direction that fails quietly: nothing clears the stamp, so they
    /// keep the lesser photograph until somebody re-asks by hand. The
    /// alternative — leaving them unstamped — makes a broken subscription into a
    /// worklist that never empties and an enrichment button that never goes
    /// quiet, which is worse and also silent.
    ///
    /// Cancellation passes straight through, or a person pressing stop would
    /// mark every source dead for the rest of the run.
    /// </remarks>
    private async Task<IReadOnlyDictionary<Mbid, Uri>> UpgradeAsync(
        List<ArtistToPicture> artists,
        HashSet<string> down,
        Tally counts,
        CancellationToken cancellationToken)
    {
        var found = new Dictionary<Mbid, Uri>();

        foreach (var (name, source) in PictureSources)
        {
            var missing = artists.Where(artist => !found.ContainsKey(artist.Id)).ToList();

            if (missing.Count == 0) break;
            if (down.Contains(name)) continue;

            try
            {
                var answered = await source.FindAsync(missing, cancellationToken)
                    .ConfigureAwait(false);

                foreach (var picture in answered) found[picture.Key] = picture.Value;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
#pragma warning disable CA1031 // A preferred source failing is not the pass failing.
            catch (Exception cause)
#pragma warning restore CA1031
            {
                counts.Failed++;
                down.Add(name);
                Log.PicturesNotFound(logger, missing.Count, $"{name}: {cause.Message}");
            }
        }

        return found;
    }

    /// <summary>
    /// One artist: ask MusicBrainz who they are, and write it onto the row.
    /// </summary>
    /// <remarks>
    /// The lookup happens outside the scope, as everywhere else here, so a
    /// MusicBrainz round trip does not hold a connection from the pool.
    ///
    /// <b>The name and the sort name are overwritten; the type and the
    /// disambiguation are not merely filled in.</b> This is the one place in the
    /// application where those four fields have a source better than a credit
    /// line. <see cref="CatalogueWriter.UpsertArtistAsync"/> deliberately writes
    /// them with <c>??=</c> and leaves the name alone, because a sleeve printing
    /// "Bowie" must not rename David Bowie — but an artist lookup is not a
    /// sleeve, it is the artist's own record, and deferring to what one release
    /// happened to print would make this pass unable to correct the very thing
    /// it exists to improve.
    /// </remarks>
    private async Task DescribeAsync(
        PendingArtist artist,
        Tally counts,
        CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;

        MusicBrainzArtist? described;

        try
        {
            described = await musicBrainz
                .GetArtistAsync(artist.Mbid, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (ProviderUnavailableException cause)
        {
            // Transient. LookupUtc stays null, so the row stays on the worklist
            // and the next run retries it — the same bargain a failed file
            // enrichment takes, and the reason the stamp is separate from every
            // field it fills.
            counts.Failed++;
            Log.ArtistNotDescribed(logger, artist.Name, cause.Message);
            return;
        }

        var scope = scopeFactory.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            var db = scope.ServiceProvider.GetRequiredService<FonotecaDbContext>();

            var row = await db.Artists
                .FirstOrDefaultAsync(a => a.Id == artist.Id, cancellationToken)
                .ConfigureAwait(false);

            // Gone since the page was claimed — a cascade from a recording a
            // scan removed. Nothing to update, and nothing wrong.
            if (row is null) return;

            // Stamped whether or not MusicBrainz had them. "We asked and the
            // artist has been deleted" is an answer, and a row left unstamped
            // on it is re-asked about on every run forever.
            row.LookupUtc = now;

            if (described is null)
            {
                Log.ArtistNotDescribed(logger, artist.Name, "no such artist");
            }
            else
            {
                // A merged artist comes back under the id it was merged into —
                // WS/2 redirects rather than refusing. The facts are still this
                // artist's, so they are written as ever; what is not done here is
                // moving the row to the new MBID, which touches follows, pictures
                // and discographies. Said out loud instead, so it is not silent.
                if (described.Id != artist.Mbid)
                {
                    Log.ArtistMerged(logger, artist.Mbid.Value, artist.Name, described.Id.Value);

                    await new Data.EventLog(db)
                        .AppendAsync(
                            DomainEvent.Create(
                                "catalogue.artist.merged",
                                RelationshipTargets.Artist,
                                artist.Mbid.Value.ToString(),
                                SystemCallerContext.SystemId,
                                now,
                                JsonSerializer.Serialize(new
                                {
                                    from = artist.Mbid.Value,
                                    to = described.Id.Value,
                                    artist = row.Id.Value,
                                })),
                            cancellationToken)
                        .ConfigureAwait(false);
                }

                // Guarded where the three below are, and for a reason they do not
                // have: MusicBrainz sends "" for absent text rather than null,
                // so `ToArtist`'s `source.Name ?? string.Empty` can hand over a
                // blank. `Name` is NOT NULL and "" satisfies that, so an
                // unguarded write replaces a usable credit-line name with
                // nothing — permanently, because the stamp goes on in the same
                // save and no endpoint clears it.
                if (!string.IsNullOrWhiteSpace(described.Name)) row.Name = described.Name;

                row.SortName = described.SortName ?? row.SortName;

                // Assigned rather than coalesced, and that is the opposite of
                // the line above on purpose. This is derived from the name that
                // was just written, so a correction that turns a non-Latin name
                // into a Latin one has to be able to clear it — coalescing would
                // leave the old transliteration printed over a name that no
                // longer needs one.
                row.LatinName = LatinNames.Of(row.Name, described.Aliases);
                row.AliasesJson = ArtistAliases.Write(described.Aliases ?? []);
                row.Type = described.Type ?? row.Type;
                row.Disambiguation = described.Disambiguation ?? row.Disambiguation;
                row.Country = described.Country;
                row.Gender = described.Gender;
                row.BeganYear = described.BeganYear;
                row.EndedYear = described.EndedYear;
                row.Ended = described.HasEnded;
                row.Genres = Joined(described.Genres);
                row.LinksJson = ArtistLinks.Write(described.Links ?? []);

                await RecordBandsAsync(db, row, described.Bands, cancellationToken)
                    .ConfigureAwait(false);

                counts.ArtistsDescribed++;
            }

            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// The bands this artist played in, as links to artists the library holds.
    /// </summary>
    /// <remarks>
    /// <b>Only groups already in the catalogue.</b> MusicBrainz knows every band
    /// a session player passed through, and minting a row for each would put
    /// artists with no tracks into a list whose whole promise is that it browses
    /// what you own — Mark Knopfler alone brings four groups this library holds
    /// nothing by. Nothing is lost: the rule this feeds asks whether the artist
    /// credited on a release is a band the artist was in, and that artist is by
    /// construction a row already.
    ///
    /// <b>Existing links are not rewritten.</b> Re-asking the whole artist
    /// worklist is a hand-written <c>UPDATE</c> clearing <c>LookupUtc</c> — the
    /// same documented path <c>AcoustIdCheckedUtc</c> takes — so this method runs
    /// again over artists it has already described, and there is no unique index
    /// on <c>Relationships</c> to catch a second copy. A membership recorded
    /// twice would count a band twice on every screen that ever groups by it.
    ///
    /// <b>Nothing is deleted either</b>, and that is a decision rather than an
    /// omission: a membership MusicBrainz has since removed leaves a stale row,
    /// which is a wrong shelf on one page, where a delete-and-reinsert would
    /// throw away a correct row every time the lookup failed halfway.
    /// </remarks>
    private static async Task RecordBandsAsync(
        FonotecaDbContext db,
        Artist member,
        IReadOnlyList<Mbid> bands,
        CancellationToken cancellationToken)
    {
        if (bands.Count == 0) return;

        var known = await db.Artists
            .Where(a => a.Mbid != null && bands.Contains(a.Mbid.Value))
            .Select(a => a.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        if (known.Count == 0) return;

        var already = await db.Relationships
            .Where(r => r.ArtistId == member.Id && r.Type == RelationshipTargets.Member)
            .Select(r => r.TargetId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var seen = already.ToHashSet();

        foreach (var band in known)
        {
            // A group that somehow lists itself. Cheap to rule out, and a
            // self-membership would make every one of its own albums read as
            // somebody else's band.
            if (band == member.Id || !seen.Add(band.Value)) continue;

            db.Relationships.Add(new Relationship
            {
                Id = Guid.CreateVersion7(),
                SourceType = RelationshipTargets.Artist,
                SourceId = member.Id.Value,
                TargetType = RelationshipTargets.Artist,
                TargetId = band.Value,
                Type = RelationshipTargets.Member,
                ArtistId = member.Id,
            });
        }
    }

    /// <summary>The genres as the column stores them, or null when there are none.</summary>
    /// <remarks>
    /// Cut on a separator rather than mid-word: a clamp that can leave
    /// "progressive ro" would put a genre in the catalogue that does not exist,
    /// which is worse than dropping it.
    /// </remarks>
    internal static string? Joined(IReadOnlyList<string> genres)
    {
        var kept = new List<string>(Math.Min(genres.Count, MaxGenres));
        var length = 0;

        foreach (var genre in genres.Take(MaxGenres))
        {
            var cost = genre.Length + (kept.Count == 0 ? 0 : 2);

            if (length + cost > MaxGenresLength) break;

            kept.Add(genre);
            length += cost;
        }

        return kept.Count == 0 ? null : string.Join(", ", kept);
    }

    /// <summary>An artist the catalogue holds and MusicBrainz has not been asked about.</summary>
    private readonly record struct PendingArtist(ArtistId Id, string Name, Mbid Mbid);

    /// <summary>A held recording or album to describe, by the MBID it was last known under.</summary>
    private readonly record struct PendingDescription<TId>(TId Id, string Title, Mbid Mbid);

    /// <summary>
    /// Held recordings MusicBrainz has not described, or described with no genre a week ago.
    /// </summary>
    /// <remarks>
    /// Held only, as every describing stage is: a recording no file holds is one
    /// the catalogue learned from a track list, and nobody browses it. The
    /// week's retry is keyed on genres alone, because they are the one part of
    /// the answer that is commonly missing and gained later; a recording with
    /// genres is never asked again.
    /// </remarks>
    private static System.Linq.Expressions.Expression<Func<Recording, bool>> UndescribedRecording(
        DateTimeOffset cutoff) =>
        recording => recording.Mbid != null
            && recording.Files.Any()
            && (recording.DescribedUtc == null
                || (recording.Genres == null && recording.DescribedUtc < cutoff));

    /// <summary>
    /// Held albums whose genres nobody has asked for, or found none of a week
    /// ago — a shop's genres included, which are MusicBrainz finding none —
    /// and that no person or agent has named the genres of.
    /// </summary>
    private static System.Linq.Expressions.Expression<Func<ReleaseGroup, bool>> UngenredAlbum(
        DateTimeOffset cutoff) =>
        group => group.Mbid != null
            && group.Files.Any()
            && group.GenresSource != GenreSources.Person
            && group.GenresSource != GenreSources.Agent
            && (group.GenresLookupUtc == null
                || ((group.Genres == null || group.GenresSource != null) && group.GenresLookupUtc < cutoff));

    /// <summary>
    /// Works some other work is a part of, not yet asked what they are a part of
    /// themselves, or found to be the top a week ago.
    /// </summary>
    /// <remarks>
    /// A query rather than an expression, because "is some work's parent" is a
    /// question about other rows. Every parent the catalogue holds was minted
    /// describing a held recording, so this is held only like every describing
    /// stage. A work found to have a parent is never asked again.
    /// </remarks>
    private static IQueryable<Work> UnclimbedWorks(FonotecaDbContext db, DateTimeOffset cutoff) =>
        db.Works.Where(work => work.Mbid != null
            && db.Works.Any(part => part.ParentId == work.Id)
            && (work.PartOfLookupUtc == null
                || (work.ParentId == null && work.PartOfLookupUtc < cutoff)));

    /// <summary>Works MusicBrainz has never been asked for their languages and parts.</summary>
    private static readonly System.Linq.Expressions.Expression<Func<Work, bool>> UndescribedWork =
        work => work.Mbid != null && work.DescribedUtc == null;

    /// <summary>
    /// Releases a file is filed under, never asked for their ASIN, script and
    /// track ids — and the editions of an album held with no pressing, where
    /// no edition of it bills anybody.
    /// </summary>
    /// <remarks>
    /// The second half because a billing is written with its artists minted
    /// only here: an edition stored by attribution bills only artists the
    /// catalogue already held, so an album billed to Various Artists alone
    /// had no album artist and was on no artist's page. Narrowed to albums
    /// billing nobody, since every stored edition of every album held to its
    /// album alone is 2,652 lookups to mend one. The group is reached through
    /// <c>ReleaseGroups</c> so every comparison has a key that cannot be null
    /// on one side: nullable against nullable is written with an
    /// <c>OR both IS NULL</c> arm, which an index cannot serve, and the credits
    /// were scanned whole once per release (over 120 s against a 30 s timeout).
    /// </remarks>
    private static IQueryable<Release> UndescribedReleases(FonotecaDbContext db) =>
        db.Releases.Where(release => release.Mbid != null
            && release.DescribedUtc == null
            && (db.MediaFiles.Any(file => file.ReleaseId == release.Id)
                || db.ReleaseGroups.Any(album => album.Id == release.ReleaseGroupId
                    && db.MediaFiles.Any(file => file.ReleaseId == null && file.ReleaseGroupId == album.Id)
                    && !db.ArtistCredits.Any(credit => credit.ReleaseGroupId == album.Id)
                    && !db.Releases.Any(edition => edition.ReleaseGroupId == album.Id
                        && db.ArtistCredits.Any(credit => credit.ReleaseId == edition.Id)))));

    /// <summary>A worklist a page at a time, each item once.</summary>
    /// <remarks>
    /// The other claims' shape, for a query whose rows a handled item leaves
    /// by being stamped: an item that failed stays in the query and is skipped
    /// by <c>seen</c>, and a page of nothing new ends it. The query orders by
    /// id before it projects, as every claim here does: EF cannot order by a
    /// member of the projection.
    /// </remarks>
    private async IAsyncEnumerable<PendingDescription<TId>> ClaimPagesAsync<TId>(
        Func<FonotecaDbContext, IQueryable<PendingDescription<TId>>> query,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
        where TId : notnull
    {
        var seen = new HashSet<TId>();

        while (!cancellationToken.IsCancellationRequested)
        {
            List<PendingDescription<TId>> page;

            var scope = scopeFactory.CreateAsyncScope();
            await using (scope.ConfigureAwait(false))
            {
                var db = scope.ServiceProvider.GetRequiredService<FonotecaDbContext>();

                page = await query(db)
                    .Take(PageSize)
                    .ToListAsync(cancellationToken)
                    .ConfigureAwait(false);
            }

            var fresh = page.Where(item => seen.Add(item.Id)).ToList();

            if (fresh.Count == 0) yield break;

            foreach (var item in fresh) yield return item;
        }
    }

    /// <summary>The parent-work worklist, a page at a time, with the same guard.</summary>
    /// <remarks>
    /// A parent minted while the stage runs joins a later page, which is how one
    /// run climbs every level.
    /// </remarks>
    private async IAsyncEnumerable<PendingDescription<WorkId>> ClaimUnclimbedWorksAsync(
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var seen = new HashSet<WorkId>();
        var cutoff = NothingFoundCutoff;

        while (!cancellationToken.IsCancellationRequested)
        {
            List<PendingDescription<WorkId>> page;

            var scope = scopeFactory.CreateAsyncScope();
            await using (scope.ConfigureAwait(false))
            {
                var db = scope.ServiceProvider.GetRequiredService<FonotecaDbContext>();

                page = await UnclimbedWorks(db, cutoff)
                    .AsNoTracking()
                    .OrderBy(w => w.Id)
                    .Select(w => new PendingDescription<WorkId>(w.Id, w.Title, w.Mbid!.Value))
                    .Take(PageSize)
                    .ToListAsync(cancellationToken)
                    .ConfigureAwait(false);
            }

            var fresh = page.Where(work => seen.Add(work.Id)).ToList();

            if (fresh.Count == 0) yield break;

            foreach (var work in fresh) yield return work;
        }
    }

    /// <summary>The recording worklist, a page at a time, with the artists' <c>seen</c> guard.</summary>
    private async IAsyncEnumerable<PendingDescription<RecordingId>> ClaimRecordingsAsync(
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var seen = new HashSet<RecordingId>();
        var cutoff = NothingFoundCutoff;

        while (!cancellationToken.IsCancellationRequested)
        {
            List<PendingDescription<RecordingId>> page;

            var scope = scopeFactory.CreateAsyncScope();
            await using (scope.ConfigureAwait(false))
            {
                var db = scope.ServiceProvider.GetRequiredService<FonotecaDbContext>();

                page = await db.Recordings
                    .AsNoTracking()
                    .Where(UndescribedRecording(cutoff))
                    .OrderBy(r => r.Id)
                    .Select(r => new PendingDescription<RecordingId>(r.Id, r.Title, r.Mbid!.Value))
                    .Take(PageSize)
                    .ToListAsync(cancellationToken)
                    .ConfigureAwait(false);
            }

            var fresh = page.Where(recording => seen.Add(recording.Id)).ToList();

            if (fresh.Count == 0) yield break;

            foreach (var recording in fresh) yield return recording;
        }
    }

    /// <summary>The album-genre worklist, a page at a time, with the same guard.</summary>
    private async IAsyncEnumerable<PendingDescription<ReleaseGroupId>> ClaimUngenredAlbumsAsync(
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var seen = new HashSet<ReleaseGroupId>();
        var cutoff = NothingFoundCutoff;

        while (!cancellationToken.IsCancellationRequested)
        {
            List<PendingDescription<ReleaseGroupId>> page;

            var scope = scopeFactory.CreateAsyncScope();
            await using (scope.ConfigureAwait(false))
            {
                var db = scope.ServiceProvider.GetRequiredService<FonotecaDbContext>();

                page = await db.ReleaseGroups
                    .AsNoTracking()
                    .Where(UngenredAlbum(cutoff))
                    .OrderBy(g => g.Id)
                    .Select(g => new PendingDescription<ReleaseGroupId>(g.Id, g.Title, g.Mbid!.Value))
                    .Take(PageSize)
                    .ToListAsync(cancellationToken)
                    .ConfigureAwait(false);
            }

            var fresh = page.Where(album => seen.Add(album.Id)).ToList();

            if (fresh.Count == 0) yield break;

            foreach (var album in fresh) yield return album;
        }
    }

    /// <summary>
    /// One held recording described again: its genres, ISRCs and every credit, through the writer.
    /// </summary>
    /// <remarks>
    /// The same lookup and the same <see cref="CatalogueWriter"/> the file stage
    /// uses, asked by the MBID the row holds — so a merged recording is folded
    /// into its survivor here exactly as it would be there, and no outcome or
    /// decided stamp is touched (rule 4). A deleted one is stamped and left: its
    /// files keep their link, and the next file stage that reaches them says so.
    /// </remarks>
    private async Task RedescribeAsync(
        PendingDescription<RecordingId> item,
        Tally counts,
        Memo memo,
        CancellationToken cancellationToken)
    {
        MusicBrainzRecording? recording;
        MusicBrainzWork? work = null;

        try
        {
            // Read from the memo, never added to it: each recording is asked here
            // once, and a backfill of the whole library would otherwise hold
            // every answer in memory for the run.
            if (!memo.Recordings.TryGetValue(item.Mbid, out recording))
            {
                recording = await musicBrainz.GetRecordingAsync(item.Mbid, cancellationToken).ConfigureAwait(false);
            }

            if (recording is not null)
            {
                work = await WorkForAsync(recording, memo, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (ProviderUnavailableException cause)
        {
            // Transient: the stamp stays as it was, and the next run asks again.
            counts.Failed++;
            Log.RecordingNotDescribed(logger, item.Title, cause.Message);
            return;
        }

        var scope = scopeFactory.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            var db = scope.ServiceProvider.GetRequiredService<FonotecaDbContext>();

            var row = await db.Recordings
                .FirstOrDefaultAsync(r => r.Id == item.Id, cancellationToken)
                .ConfigureAwait(false);

            if (row is null) return;

            if (recording is null)
            {
                row.DescribedUtc = StoreTime.ToStorePrecision(clock.UtcNow);
                Log.RecordingNotDescribed(logger, item.Title, "no such recording");
            }
            else
            {
                await new CatalogueWriter(db, memo.Artists, clock)
                    .UpsertAsync(recording, work, cancellationToken, item.Mbid)
                    .ConfigureAwait(false);
            }

            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>One held album's genres, stamped whether or not MusicBrainz has any.</summary>
    /// <remarks>A shop's genres stand until MusicBrainz has some of its own (ADR 0020).</remarks>
    private async Task GenresAsync(
        PendingDescription<ReleaseGroupId> album,
        Tally counts,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<string>? genres;

        try
        {
            genres = await musicBrainz.GetReleaseGroupGenresAsync(album.Mbid, cancellationToken).ConfigureAwait(false);
        }
        catch (ProviderUnavailableException cause)
        {
            counts.Failed++;
            Log.RecordingNotDescribed(logger, album.Title, cause.Message);
            return;
        }

        var scope = scopeFactory.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            var db = scope.ServiceProvider.GetRequiredService<FonotecaDbContext>();

            var row = await db.ReleaseGroups
                .FirstOrDefaultAsync(g => g.Id == album.Id, cancellationToken)
                .ConfigureAwait(false);

            if (row is null) return;

            row.GenresLookupUtc = StoreTime.ToStorePrecision(clock.UtcNow);

            if (!GenreSources.IsDecided(row.GenresSource) && (genres is { Count: > 0 } || row.GenresSource is null))
            {
                row.Genres = Joined(genres ?? []);
                row.GenresSource = null;
            }

            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>One parent work asked what it is a part of, stamped whether or not it is part of anything.</summary>
    /// <remarks>
    /// Asked by the MBID the row holds. A deleted work is stamped and keeps no
    /// parent; a merged one answers with its survivor's, whose parent is this
    /// row's too.
    /// </remarks>
    private async Task ClimbAsync(
        PendingDescription<WorkId> item,
        Tally counts,
        CancellationToken cancellationToken)
    {
        MusicBrainzWork? work;

        try
        {
            work = await musicBrainz.GetWorkAsync(item.Mbid, cancellationToken).ConfigureAwait(false);
        }
        catch (ProviderUnavailableException cause)
        {
            counts.Failed++;
            Log.RecordingNotDescribed(logger, item.Title, cause.Message);
            return;
        }

        var scope = scopeFactory.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            var db = scope.ServiceProvider.GetRequiredService<FonotecaDbContext>();

            var row = await db.Works
                .FirstOrDefaultAsync(w => w.Id == item.Id, cancellationToken)
                .ConfigureAwait(false);

            if (row is null) return;

            row.PartOfLookupUtc = StoreTime.ToStorePrecision(clock.UtcNow);

            if (work is not null)
            {
                await new CatalogueWriter(db, new HashSet<Mbid>(), clock)
                    .PartOfAsync(row, work, cancellationToken)
                    .ConfigureAwait(false);
            }

            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>One work asked for its languages and its parts, stamped whether or not MusicBrainz still knows it.</summary>
    /// <remarks>
    /// Its place is kept only among the parts of the parent this row already
    /// names: a work can be a part of two, and a movement number is a number
    /// in one particular order.
    /// </remarks>
    private async Task DescribeWorkAsync(
        PendingDescription<WorkId> item,
        Tally counts,
        CancellationToken cancellationToken)
    {
        MusicBrainzWork? work;

        try
        {
            work = await musicBrainz.GetWorkAsync(item.Mbid, cancellationToken).ConfigureAwait(false);
        }
        catch (ProviderUnavailableException cause)
        {
            counts.Failed++;
            Log.RecordingNotDescribed(logger, item.Title, cause.Message);
            return;
        }

        var scope = scopeFactory.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            var db = scope.ServiceProvider.GetRequiredService<FonotecaDbContext>();

            var row = await db.Works
                .FirstOrDefaultAsync(w => w.Id == item.Id, cancellationToken)
                .ConfigureAwait(false);

            if (row is null) return;

            row.DescribedUtc = StoreTime.ToStorePrecision(clock.UtcNow);

            if (work is not null)
            {
                var parent = row.ParentId is { } parentId
                    ? await db.Works.Where(w => w.Id == parentId).Select(w => w.Mbid).FirstOrDefaultAsync(cancellationToken)
                        .ConfigureAwait(false)
                    : null;

                new CatalogueWriter(db, new HashSet<Mbid>(), clock)
                    .Describe(row, work, underItsParent: parent is not null && work.ParentId == parent);
            }

            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>One filed release asked for its ASIN, script, track ids and billing, stamped whether or not MusicBrainz still knows it.</summary>
    /// <remarks>
    /// Onto the track rows already there, slot by slot: the track list itself
    /// is the attribution pass's to rewrite. The billing line is written again
    /// with its artists minted, and the album's first-release year where it has
    /// none — a download is filed before enrichment has met its artist, and
    /// without either its folder is never named.
    /// </remarks>
    private async Task DescribeReleaseAsync(
        PendingDescription<ReleaseId> item,
        Tally counts,
        CancellationToken cancellationToken)
    {
        MusicBrainzRelease? release;

        try
        {
            release = await musicBrainz.GetReleaseAsync(item.Mbid, cancellationToken).ConfigureAwait(false);
        }
        catch (ProviderUnavailableException cause)
        {
            counts.Failed++;
            Log.RecordingNotDescribed(logger, item.Title, cause.Message);
            return;
        }

        var scope = scopeFactory.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            var db = scope.ServiceProvider.GetRequiredService<FonotecaDbContext>();

            var row = await db.Releases
                .Include(r => r.Tracks)
                .FirstOrDefaultAsync(r => r.Id == item.Id, cancellationToken)
                .ConfigureAwait(false);

            if (row is null) return;

            row.DescribedUtc = StoreTime.ToStorePrecision(clock.UtcNow);

            if (release is not null)
            {
                row.Asin = ReleaseAttributionService.ReleaseWriter.Clamp(release.Asin, 20);
                row.Script = ReleaseAttributionService.ReleaseWriter.Clamp(release.Script, 10);

                var printed = release.Tracks
                    .GroupBy(track => (track.DiscNumber, track.Position))
                    .ToDictionary(slot => slot.Key, slot => slot.First());

                foreach (var track in row.Tracks)
                {
                    if (!printed.TryGetValue((track.DiscNumber, track.Position), out var slot)) continue;

                    var disc = release.Media?.FirstOrDefault(medium => medium.Position == track.DiscNumber);

                    track.Mbid = slot.Id ?? track.Mbid;
                    track.MediumTitle = ReleaseAttributionService.ReleaseWriter.Clamp(disc?.Title, 1000);
                    track.MediumFormat = ReleaseAttributionService.ReleaseWriter.Clamp(disc?.Format, 100) ?? track.MediumFormat;
                }

                if (row.ReleaseGroupId is { } groupId
                    && await db.ReleaseGroups.FirstOrDefaultAsync(g => g.Id == groupId, cancellationToken).ConfigureAwait(false) is { } group)
                {
                    group.FirstReleaseYear ??= release.ReleaseGroupFirstYear;
                }

                await new ReleaseAttributionService.ReleaseWriter(db)
                    .ApplyCreditsAsync(row, release, cancellationToken, mint: true)
                    .ConfigureAwait(false);
            }

            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>The network half: which recording is this, and what is it?</summary>
    private async Task<Resolution> ResolveAsync(
        PendingFile file,
        Memo memo,
        CancellationToken cancellationToken)
    {
        try
        {
            var matches = await MatchesForAsync(file, memo, cancellationToken).ConfigureAwait(false);

            // "Asked and told nothing" is worth storing; "never asked" is not,
            // and an empty document for the second would read as the first. Both
            // arrive as an empty list, so the two are told apart by the file's
            // own columns — which is sound only because a fingerprintless file
            // never writes its emptiness into the memo. See MatchesForAsync.
            var asked = file.Fingerprint is { Length: > 0 } && file.FingerprintDuration is not null;
            var evidence = asked ? matches : null;

            // The recording-level collapse, and the right one here — its own
            // documentation says so, and says equally plainly that it is the
            // wrong one for AcoustIdSelection, which is choosing something else.
            // Derived from the answer on every call rather than memoised beside
            // it, because it is a rule and the answer is a fact: caching a rule's
            // output leaves the cache quietly wrong the day the rule changes.
            var candidates = RecordingCandidates.From(matches);

            if (candidates.Count == 0)
            {
                return new Resolution(EnrichmentOutcome.NoRecording, null, null, null, evidence);
            }

            var mbid = candidates[0].Id;

            if (!memo.Recordings.TryGetValue(mbid, out var recording))
            {
                recording = await musicBrainz.GetRecordingAsync(mbid, cancellationToken).ConfigureAwait(false);
                memo.Recordings[mbid] = recording;
            }

            if (recording is null)
            {
                // AcoustID still points at an MBID MusicBrainz has deleted. A
                // merged one never lands here: WS/2 redirects it to the survivor.
                // Recorded rather than retried: the answer will not change until
                // AcoustID's links are updated, which is not on our schedule.
                return new Resolution(
                    EnrichmentOutcome.RecordingNotFound, null, null, mbid.Value.ToString(), evidence);
            }

            var work = await WorkForAsync(recording, memo, cancellationToken).ConfigureAwait(false);

            return new Resolution(EnrichmentOutcome.Linked, recording, work, null, evidence, mbid);
        }
        catch (ProviderUnavailableException cause)
        {
            return new Resolution(EnrichmentOutcome.LookupFailed, null, null, cause.Message);
        }
    }

    /// <summary>
    /// What AcoustID says about this file's audio, asked once per cluster.
    /// </summary>
    /// <remarks>
    /// The whole answer rather than the recording it collapses to, so the row
    /// can keep the evidence — see <c>MediaFile.AcoustIdMatchesJson</c>. Which
    /// recording it names is <see cref="RecordingCandidates"/>'s job and is
    /// worked out by the caller: one AcoustID cluster is routinely linked to
    /// several recordings by people who disagreed about which it was, and one
    /// recording routinely spans several clusters.
    ///
    /// No threshold is applied. Identification already refused to record an
    /// AcoustID for anything below one, so every file reaching this pass carries
    /// a cluster that cleared both the score and the margin; asking for a second
    /// opinion here would be re-litigating a decision with less evidence than the
    /// decision had.
    /// </remarks>
    private async Task<IReadOnlyList<AcoustIdMatch>> MatchesForAsync(
        PendingFile file,
        Memo memo,
        CancellationToken cancellationToken)
    {
        if (memo.Clusters.TryGetValue(file.AcoustId, out var cached)) return cached;

        // A file with no stored fingerprint cannot be asked about without
        // reopening it, which is the one thing this pass does not do. It happens
        // when identification adopted an AcoustID straight from the file's tags
        // — the cheap path that never fingerprints — so the tag is trustworthy
        // and the fingerprint simply does not exist yet. The next identification
        // pass has no work for it either; that is a gap worth closing when
        // something needs it, and not by opening files here.
        //
        // It does not reach the memo, and that is the correction rather than an
        // omission. The memo is keyed on the *cluster* and answers "what did
        // AcoustID say about this audio"; this is a fact about one file's
        // columns. Recorded against the cluster, the next file sharing it — with
        // a perfectly good fingerprint — reads an empty answer nobody asked for,
        // is never looked up, and now has that emptiness written into its
        // evidence column and believed for a week.
        if (file.Fingerprint is not { Length: > 0 } || file.FingerprintDuration is not { } duration)
        {
            return [];
        }

        var matches = await acoustId
            .LookupAsync(new AudioFingerprint(file.Fingerprint, duration), cancellationToken)
            .ConfigureAwait(false);

        memo.Clusters[file.AcoustId] = matches;
        return matches;
    }

    /// <summary>The composition, asked once per work rather than once per file.</summary>
    private async Task<MusicBrainzWork?> WorkForAsync(
        MusicBrainzRecording recording,
        Memo memo,
        CancellationToken cancellationToken)
    {
        if (recording.WorkId is not { } workId) return null;

        if (memo.Works.TryGetValue(workId, out var cached)) return cached;

        var work = await musicBrainz.GetWorkAsync(workId, cancellationToken).ConfigureAwait(false);

        memo.Works[workId] = work;
        return work;
    }

    private async Task Report(string jobId, int processed, int total, string? current, string state)
    {
        // What the status endpoint answers too. Only the files stage set it
        // before, so every later stage read as 0 to a page that missed the live
        // messages — the booklet stage looked idle for three hours.
        if (state == "running") _progress = new EnrichmentProgress(jobId, processed, total, current);

        var message = new JobProgressMessage(jobId, JobKind, state, processed, total, current, clock.UtcNow);

        await hub.Clients.All.JobProgress(message).ConfigureAwait(false);
    }

    /// <summary>Mutable counters, held by one thread — the loop is the only writer.</summary>
    private sealed class Tally
    {
        public int Examined;
        public int Linked;
        public int NoRecording;
        public int RecordingNotFound;
        public int Failed;
        public int ArtistsDescribed;

        public int ArtistsPictured;

        public int AlbumsAnimated;

        public int AlbumsWithBooklets;

        public int RecordingsWithLyrics;

        /// <summary>
        /// Rows a shop named that this run had not written down before.
        /// </summary>
        /// <remarks>
        /// <b>Not "records the library is missing", and the difference grew when
        /// the cut moved to read time.</b> Everything a shop lists is stored now
        /// — singles, promos and copies of albums already held — so this counts
        /// what was written, which is the only thing the pass knows. How many of
        /// them are worth showing is <c>Discography.IsGap</c>'s answer and it is
        /// given per page load, not per run.
        /// </remarks>
        public int RecordsDiscovered;
    }

    /// <summary>
    /// What this run has already asked about.
    /// </summary>
    /// <remarks>
    /// Per run rather than a long-lived cache, because a cache that outlives the
    /// pass has to decide when a MusicBrainz answer goes stale, and nothing here
    /// needs that decision yet. The dictionaries store nulls too: "we asked and
    /// MusicBrainz said no" is exactly as worth remembering as an answer, and a
    /// <c>TryGetValue</c> that misses on it would re-ask once per file.
    ///
    /// <see cref="Artists"/> is not a lookup cache but a count — how many
    /// distinct artists this run touched, for the summary.
    /// </remarks>
    private sealed class Memo
    {
        /// <summary>
        /// AcoustID's whole answer per cluster, not the recording it collapses to.
        /// </summary>
        /// <remarks>
        /// It used to hold the winning MBID. Holding the answer instead is what
        /// lets every file sharing a cluster have the evidence stamped on it
        /// rather than only the first one that asked — the memo exists so five
        /// encodings of a track cost one lookup, and a per-file cache that only
        /// the first of the five got would make that saving visible as a gap.
        /// It is also smaller than it looks beside <see cref="Recordings"/>,
        /// which holds whole MusicBrainz recordings with up to 25 releases each.
        /// </remarks>
        public Dictionary<AcoustId, IReadOnlyList<AcoustIdMatch>> Clusters { get; } = [];

        public Dictionary<Mbid, MusicBrainzRecording?> Recordings { get; } = [];

        public Dictionary<Mbid, MusicBrainzWork?> Works { get; } = [];

        public HashSet<Mbid> Artists { get; } = [];
    }

    /// <remarks>
    /// <see cref="Cluster"/> is nullable only because the column is; the worklist
    /// predicate guarantees it is set on every row that reaches here.
    /// </remarks>
    private readonly record struct PendingFile(
        MediaFileId Id,
        string Path,
        AcoustId? Cluster,
        string? Fingerprint,
        TimeSpan? FingerprintDuration)
    {
        public AcoustId AcoustId => Cluster!.Value;
    }

    /// <summary>What the network said about one file, before any row is touched.</summary>
    /// <remarks>
    /// <see cref="Matches"/> is AcoustID's raw answer, carried back so the row
    /// can keep it. Null means nothing was asked — a file with no stored
    /// fingerprint, or a lookup that failed — which is different from an answer
    /// that named nothing, and only the second is worth writing down.
    ///
    /// <see cref="Asked"/> is the MBID AcoustID named. It differs from
    /// <see cref="Recording"/>'s id when MusicBrainz has since merged it, and
    /// AcoustID's links trail MusicBrainz's merges, so this is where most merges
    /// are first seen.
    /// </remarks>
    private readonly record struct Resolution(
        EnrichmentOutcome Outcome,
        MusicBrainzRecording? Recording,
        MusicBrainzWork? Work,
        string? Detail,
        IReadOnlyList<AcoustIdMatch>? Matches = null,
        Mbid? Asked = null);
}

/// <summary>
/// The <c>SourceType</c> and <c>TargetType</c> strings <see cref="Relationship"/> uses.
/// </summary>
/// <remarks>
/// Constants rather than literals because they are matched in queries as well as
/// written, and a typo in one of the two places is a link that silently never
/// resolves — the failure mode a browse page shows as "this artist has no
/// tracks" rather than as an error.
/// </remarks>
public static class RelationshipTargets
{
    /// <summary>
    /// The relationship type recording that one artist played in another.
    /// </summary>
    /// <remarks>
    /// The only artist-to-artist link the catalogue stores, and the only
    /// <c>Relationship</c> row with neither a recording nor a work on the far
    /// end. Existing queries cannot pick it up by accident: they all reach
    /// relationships through <c>recording.Relationships</c> or
    /// <c>work.Relationships</c>, which are scoped by those foreign keys, and
    /// both are null here.
    /// </remarks>
    public const string Member = "member";

    public const string Artist = "artist";
    public const string Recording = "recording";
    public const string Work = "work";
}

/// <summary>What a request to start a pass did.</summary>
public sealed record EnrichmentOutcomeStatus(EnrichmentStatus Status, string? JobId);

public enum EnrichmentStatus
{
    /// <summary>Running in the background; <c>JobId</c> is populated.</summary>
    Started = 0,

    /// <summary>A scan, an identification or another enrichment holds the gate.</summary>
    AlreadyRunning = 1,
}

/// <summary>What a run would have to ask about, by kind of question.</summary>
/// <param name="Files">Identified files with no recording yet.</param>
/// <param name="Artists">Artists MusicBrainz has never been asked to describe.</param>
/// <param name="Portraits">
/// Artists nobody has looked for a picture of. Counted separately because it is
/// not the same work: a described artist cost a gated MusicBrainz turn, and a
/// picture costs a two-hundred-and-fiftieth of one batched query.
/// </param>
/// <param name="Discographies">
/// Artists nobody has asked MusicBrainz what they released. Counted apart from
/// <paramref name="Artists"/> for the reason the portraits are: same rows,
/// different work, and a person reading one number would be told to expect the
/// wrong wait.
///
/// <b>No longer the small one.</b> While this was the followed set it was single
/// figures beside three counts in the thousands; it is now every artist with an
/// MBID that has never been browsed, so on a fresh library it is the largest
/// number on the panel and the slowest stage behind it — one gated browse each,
/// plus the shops.
/// </param>
/// <param name="Articles">
/// Artists and held albums nobody has looked for a Wikipedia article about. One
/// number for both, because it is one kind of work: a batched query per 250.
/// </param>
/// <param name="Banners">Album artists nobody has looked for a banner of.</param>
/// <param name="Motion">Held albums nobody has looked for motion artwork of, or found none of a week ago.</param>
/// <param name="Booklets">Held albums nobody has looked for booklets of, or found none of a week ago.</param>
/// <param name="Recordings">Held recordings MusicBrainz has not described, or described with no genre a week ago.</param>
/// <param name="Genres">Held albums whose genres nobody has asked for, or found none of a week ago.</param>
/// <param name="Lyrics">Held recordings nobody has looked for the words of, or found none of a week ago.</param>
/// <param name="Works">Works nobody has asked MusicBrainz for their languages and parts.</param>
/// <param name="Releases">Releases a file is filed under, never asked for their ASIN, script and track ids.</param>
/// <param name="Covers">Sleeves the tag write would draw from that nobody has asked for, or found none of a week ago.</param>
/// <param name="GenreDescriptions">Genres whose article nobody has asked for, or found none of a week ago.</param>
/// <param name="ShopGenres">Held albums MusicBrainz has no genre for that no shop has been asked about, or had none for a week ago.</param>
public sealed record EnrichmentPending(
    int Files,
    int Artists,
    int Portraits,
    int Discographies,
    int Articles,
    int Banners,
    int Motion,
    int Booklets,
    int Recordings,
    int Genres,
    int ParentWorks,
    int Lyrics,
    int Works,
    int Releases,
    int Covers,
    int Classical,
    int GenreDescriptions,
    int ShopGenres)
{
    /// <summary>The size of the job, which is what "is there anything to do" reads.</summary>
    /// <remarks>
    /// Portraits are in the sum, and they had to be. Every artist in this
    /// catalogue was described before pictures existed, so on the library this
    /// was written against <see cref="Files"/> and <see cref="Artists"/> are both
    /// zero and the button is disabled — a stage left out of this total is a
    /// stage that can never be reached.
    /// </remarks>
    public int Total =>
        Files + Artists + Portraits + Discographies + Articles + Banners + Motion + Booklets + Recordings + Genres
        + ParentWorks + Lyrics + Works + Releases + Covers + Classical + GenreDescriptions + ShopGenres;
}

/// <summary>Where a running pass has got to.</summary>
public sealed record EnrichmentProgress(string JobId, int Processed, int Total, string? CurrentFile);

/// <summary>
/// What one pass did.
/// </summary>
/// <remarks>
/// Every count is an <c>int</c> rather than a <c>long</c> so the generated
/// TypeScript types them as <c>number</c> under <c>NumberHandling.Strict</c>.
/// </remarks>
public sealed record EnrichmentSummary(
    string JobId,
    DateTimeOffset StartedAtUtc,
    DateTimeOffset CompletedAtUtc,
    long DurationMilliseconds,

    /// <summary>Files taken off the worklist.</summary>
    int Examined,

    /// <summary>Files now linked to a recording.</summary>
    int Linked,

    /// <summary>
    /// Files whose AcoustID cluster names no MusicBrainz recording.
    /// </summary>
    /// <remarks>
    /// The ordinary shortfall, and not a failure: a cluster is a fingerprint
    /// grouping, and linking one to MusicBrainz is a separate act of curation
    /// that nobody may have performed for this audio.
    /// </remarks>
    int NoRecording,

    /// <summary>Files whose recording MBID MusicBrainz no longer has. Deleted.</summary>
    int RecordingNotFound,

    /// <summary>Transient failures. These stay on the worklist for the next run.</summary>
    int Failed,

    /// <summary>Distinct recordings this run looked up.</summary>
    int Recordings,

    /// <summary>Distinct works this run looked up.</summary>
    int Works,

    /// <summary>Distinct artists this run credited.</summary>
    int Artists,

    /// <summary>
    /// Artists MusicBrainz described this run.
    /// </summary>
    /// <remarks>
    /// Not a subset of <see cref="Artists"/> and routinely much larger than it:
    /// that count is the artists this run's <i>files</i> credited, and this one
    /// is the artists the catalogue held that nobody had asked about — which on
    /// the first run is every artist in the library and on later runs is
    /// whatever the files added.
    /// </remarks>
    int ArtistsDescribed,

    /// <summary>Artists a picture was found for this run.</summary>
    /// <remarks>
    /// Reported beside <paramref name="ArtistsDescribed"/> and not folded into
    /// it: they are two services answering two questions, and about a quarter of
    /// a library has a description and no photograph. A single number would make
    /// that quarter look like a failure of the artist stage.
    /// </remarks>
    int ArtistsPictured,

    /// <summary>Albums whose motion artwork was found this run.</summary>
    int AlbumsAnimated,

    /// <summary>Albums a booklet was found for this run.</summary>
    int AlbumsWithBooklets,

    /// <summary>Recordings LRCLIB answered for this run: their words, or that they have none.</summary>
    int RecordingsWithLyrics,

    bool Cancelled);
