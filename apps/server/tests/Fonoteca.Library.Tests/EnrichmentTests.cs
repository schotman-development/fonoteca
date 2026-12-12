using Fonoteca.Kernel.Jobs;
using Fonoteca.Library.Enrichment;
using Fonoteca.Library.Index;
using Fonoteca.Sdk.MusicBrainz;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fonoteca.Library.Tests;

public sealed class EnrichmentTests(Postgres postgres)
{
    private static readonly Guid ArtistId = Guid.Parse("b10bbbfc-cf9e-42e0-be17-e2c3e1d2600d");
    private static readonly Guid ReleaseId = Guid.Parse("11111111-2222-3333-4444-5555555555ab");

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private async Task<(TestLibrary Library, LibraryEnrichment Pass)> StartAsync(Asked fake)
    {
        var library = await TestLibrary.CreateAsync(postgres);
        library.Add(1, "Miles/Kind of Blue/01.flac", 200, $"musicbrainz_artistid={ArtistId}", $"musicbrainz_albumid={ReleaseId}", "title=So What", "album=Kind of Blue", "artist=Miles Davis");
        library.Add(1, "Miles/Kind of Blue/02.flac", 210, $"musicbrainz_artistid={ArtistId}", $"musicbrainz_albumid={ReleaseId}", "title=Freddie", "album=Kind of Blue", "artist=Miles Davis");
        library.Add(1, "Other/Plain/01.flac", 300, "title=Plain", "album=Plain", "artist=Nobody");
        await library.ScanAsync();
        var pass = new LibraryEnrichment(library.Get<IDbContextFactory<LibraryDbContext>>(), fake, new Log(library.Told), NullLogger<LibraryEnrichment>.Instance);
        return (library, pass);
    }

    private static Task RunAsync(LibraryEnrichment pass) => ((IPassRunner)pass).RunAsync(Cancel);

    [Fact]
    public async Task EachIdTheFilesStateIsAskedOnceAndAFileWithNoIdIsNotAsked()
    {
        var fake = new Asked();
        var (library, pass) = await StartAsync(fake);
        await using var _ = library;

        await RunAsync(pass);

        Assert.Equal([ArtistId], fake.Artists);
        Assert.Equal([ReleaseId], fake.Releases);
        var progress = Assert.Single(await ((IJobSource)pass).GetProgressAsync(Cancel));
        Assert.Equal(("Enrich", JobState.Finished, 2L), (progress.Pass, progress.State, progress.ItemsDone));
        Assert.Contains(library.Told, told => told.Source == "Library.Enrich");
    }

    [Fact]
    public async Task AnArtistMusicBrainzAlreadyHoldsIsNotAskedAgain()
    {
        var fake = new Asked { KeptArtist = true };
        var (library, pass) = await StartAsync(fake);
        await using var _ = library;

        await RunAsync(pass);

        Assert.Empty(fake.Artists);
        Assert.Equal([ReleaseId], fake.Releases);
    }

    [Fact]
    public async Task ThingsMusicBrainzDoesNotKnowAreCountedAndTold()
    {
        var fake = new Asked { KnowsNothing = true };
        var (library, pass) = await StartAsync(fake);
        await using var _ = library;

        await RunAsync(pass);

        var told = Assert.Single(library.Told, each => each.Source == "Library.Enrich");
        Assert.Contains("2 unknown", told.Sentence, StringComparison.Ordinal);
    }

    [Fact]
    public async Task MusicBrainzNotAnsweringEndsThePassWithNothingToldAndTheNextRunAsksAgain()
    {
        var fake = new Asked { Unreachable = true };
        var (library, pass) = await StartAsync(fake);
        await using var _ = library;

        await RunAsync(pass);

        Assert.Equal(1, fake.Calls);
        Assert.DoesNotContain(library.Told, told => told.Source == "Library.Enrich");
        Assert.NotEqual(JobState.Finished, Assert.Single(await ((IJobSource)pass).GetProgressAsync(Cancel)).State);

        fake.Unreachable = false;
        await RunAsync(pass);
        Assert.Equal([ArtistId], fake.Artists);
        Assert.Equal([ReleaseId], fake.Releases);
    }

    private sealed class Asked : IMusicBrainz
    {
        public List<Guid> Artists { get; } = [];
        public List<Guid> Releases { get; } = [];
        public bool KeptArtist { get; init; }
        public bool KnowsNothing { get; init; }
        public bool Unreachable { get; set; }
        public int Calls { get; private set; }

        public Task<MusicBrainzArtist?> FindArtistAsync(Guid artistId, CancellationToken cancellationToken)
        {
            Calls++;
            if (Unreachable)
            {
                throw new MusicBrainzUnavailableException("down");
            }

            Artists.Add(artistId);
            return Task.FromResult<MusicBrainzArtist?>(KnowsNothing ? null : new MusicBrainzArtist(artistId, "Miles Davis", null, null, null, null, null, null, null, false, [], [], [], []));
        }

        public Task<KeptArtist?> FindKeptArtistAsync(Guid artistId, CancellationToken cancellationToken) =>
            Task.FromResult<KeptArtist?>(KeptArtist ? new KeptArtist(null, DateTimeOffset.UtcNow) : null);

        public Task<MusicBrainzRelease?> FindReleaseAsync(Guid releaseId, CancellationToken cancellationToken)
        {
            Releases.Add(releaseId);
            return Task.FromResult<MusicBrainzRelease?>(KnowsNothing ? null : new MusicBrainzRelease(releaseId, "Kind of Blue", null, null, null, null, null, null, null, []));
        }

        public Task<MusicBrainzArtist?> AskArtistAgainAsync(Guid artistId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<MusicBrainzWork?> FindWorkAsync(Guid workId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<MusicBrainzReleaseHit>> SearchReleasesAsync(string query, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
