using Fonoteca.Kernel.Jobs;
using Fonoteca.Kernel.NeedsYou;
using Fonoteca.Library.Duplicates;
using Fonoteca.Library.Identify;
using Fonoteca.Library.Incomplete;
using Fonoteca.Library.Index;
using Fonoteca.Library.Needs;
using Fonoteca.Library.Quality.Integrity;
using Fonoteca.Sdk.MusicBrainz;
using Microsoft.EntityFrameworkCore;

namespace Fonoteca.Library.Tests;

public sealed class NeedsYouTests(Postgres postgres)
{
    private const string Release = "11111111-2222-3333-4444-5555555555ab";
    private const string Recording = "22222222-2222-3333-4444-555555555501";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static async Task<TestLibrary> LibraryWithADuplicateAsync(Postgres postgres)
    {
        var library = await TestLibrary.CreateAsync(postgres);
        library.Add(1, "A/Same/01.flac", 400, "title=One", "album=Same", "artist=Dup", $"musicbrainz_trackid={Recording}");
        library.Add(1, "B/Same/01.flac", 410, "title=One", "album=Same", "artist=Dup", $"musicbrainz_trackid={Recording}");
        library.Add(1, "C/Other/01.flac", 420, "title=One", "album=Other", "artist=Dup", $"musicbrainz_trackid={Recording}");
        await library.ScanAsync();
        return library;
    }

    [Fact]
    public async Task ADuplicateIsListedWithItsCopiesAndTheCopyKeptSettlesIt()
    {
        await using var library = await LibraryWithADuplicateAsync(postgres);
        var duplicates = library.Get<IDuplicates>();

        var open = Assert.Single(await duplicates.ListAsync(Cancel));
        var kept = open.Copies.Single(copy => copy.Path == "B/Same/01.flac");
        var answered = await duplicates.KeepAsync(open.Id, kept.Id, Cancel);

        Assert.Equal(["A/Same/01.flac", "B/Same/01.flac"], open.Copies.Select(copy => copy.Path));
        Assert.Equal("Dup", open.Artist);
        Assert.NotNull(answered);
        Assert.Null(answered.NextId);
        Assert.Empty(await duplicates.ListAsync(Cancel));
        Assert.Null(await duplicates.FindAsync(open.Id, Cancel));
    }

    [Fact]
    public async Task ACopyThatIsNotOneOfTheQuestionsIsRefusedAndNothingIsKept()
    {
        await using var library = await LibraryWithADuplicateAsync(postgres);
        var duplicates = library.Get<IDuplicates>();
        var open = Assert.Single(await duplicates.ListAsync(Cancel));
        var stranger = (await library.Get<IDbContextFactory<LibraryDbContext>>().CreateDbContextAsync(Cancel)).Songs
            .Single(song => song.Path == "C/Other/01.flac").Key;

        Assert.Null(await duplicates.KeepAsync(open.Id, stranger, Cancel));
        Assert.Null(await duplicates.KeepAsync("no-such-question", open.Copies[0].Id, Cancel));
        Assert.Single(await duplicates.ListAsync(Cancel));
    }

    [Fact]
    public async Task TheAnswerSurvivesARescanButAnotherCopyArrivingAsksAgain()
    {
        await using var library = await LibraryWithADuplicateAsync(postgres);
        var duplicates = library.Get<IDuplicates>();
        var open = Assert.Single(await duplicates.ListAsync(Cancel));
        await duplicates.KeepAsync(open.Id, open.Copies[0].Id, Cancel);

        await library.ScanAsync();
        Assert.Empty(await duplicates.ListAsync(Cancel));

        library.Add(1, "D/Same/01.flac", 430, "title=One", "album=Same", "artist=Dup", $"musicbrainz_trackid={Recording}");
        await library.ScanAsync();
        var again = Assert.Single(await duplicates.ListAsync(Cancel));
        Assert.Equal(open.Id, again.Id);
        Assert.Equal(3, again.Copies.Count);
    }

    [Fact]
    public async Task AnswerGivesTheNextQuestionOfTheQueueAndTheNextOneIsStillTheSameAfterwards()
    {
        await using var library = await TestLibrary.CreateAsync(postgres);
        foreach (var (name, recording) in new[] { ("Alpha", "aaaaaaaa-0000-0000-0000-000000000001"), ("Beta", "aaaaaaaa-0000-0000-0000-000000000002") })
        {
            library.Add(1, $"A/{name}/01.flac", 300 + name.Length, $"title={name}", $"album={name}", $"musicbrainz_trackid={recording}");
            library.Add(1, $"B/{name}/01.flac", 500 + name.Length, $"title={name}", $"album={name}", $"musicbrainz_trackid={recording}");
        }

        await library.ScanAsync();
        var duplicates = library.Get<IDuplicates>();
        var all = await duplicates.ListAsync(Cancel);

        var first = await duplicates.FindAsync(all[0].Id, Cancel);
        var answered = await duplicates.KeepAsync(all[0].Id, all[0].Copies[0].Id, Cancel);

        Assert.Equal("Alpha", all[0].Title);
        Assert.Equal((1, 2, null, all[1].Id), (first!.Position, first.Total, first.PreviousId, first.NextId));
        Assert.Equal(all[1].Id, answered!.NextId);
        var second = await duplicates.FindAsync(all[1].Id, Cancel);
        Assert.Equal((1, 1), (second!.Position, second.Total));
    }

    private static string DamagedFlac(TestLibrary library, string path, int pitch)
    {
        var file = library.Add(1, path, pitch, "title=" + path, "album=Hurt", "artist=Them");
        var bytes = File.ReadAllBytes(file);
        Array.Fill(bytes, (byte)0xFF, bytes.Length * 3 / 4, 200);
        File.WriteAllBytes(file, bytes);
        return file;
    }

    private static async Task CheckAsync(TestLibrary library) =>
        await ((LibraryIntegrity)library.Get<ILibraryIntegrity>()).RunAsync();

    [Fact]
    public async Task AFileThatDoesNotDecodeToItsEndIsDamagedAndAnIntactOneIsNot()
    {
        await using var library = await TestLibrary.CreateAsync(postgres);
        DamagedFlac(library, "Hurt/01 broken.flac", 300);
        library.Add(1, "Hurt/02 fine.flac", 310, "title=Fine", "album=Hurt", "artist=Them");
        await library.ScanAsync();

        await CheckAsync(library);

        var damaged = Assert.Single(await library.Get<IDamagedFiles>().ListAsync(Cancel));
        Assert.Equal("Hurt/01 broken.flac", damaged.Path);
        Assert.NotEmpty(damaged.Message);
    }

    [Fact]
    public async Task AMissingProgramStopsThePassAndMarksNoFile()
    {
        await using var library = await TestLibrary.CreateAsync(postgres);
        DamagedFlac(library, "Hurt/01 broken.flac", 300);
        await library.ScanAsync();
        library.Options.FfmpegPath = "ffmpeg-that-is-not-installed";

        await CheckAsync(library);

        await using var context = await library.Get<IDbContextFactory<LibraryDbContext>>().CreateDbContextAsync(Cancel);
        Assert.Empty(context.Integrity);
        Assert.Empty(await library.Get<IDamagedFiles>().ListAsync(Cancel));
    }

    [Fact]
    public async Task AFileAlreadyCheckedIsNotDecodedAgainUntilItChanges()
    {
        await using var library = await TestLibrary.CreateAsync(postgres);
        var file = DamagedFlac(library, "Hurt/01 broken.flac", 300);
        await library.ScanAsync();
        await CheckAsync(library);
        library.Options.FfmpegPath = "ffmpeg-that-is-not-installed";

        await CheckAsync(library);

        Assert.Single(await library.Get<IDamagedFiles>().ListAsync(Cancel));
        Assert.True(File.Exists(file));
    }

    [Fact]
    public async Task ReplacingADamagedFileWithAnIntactOneEndsTheQuestionAfterTheNextScanAndCheck()
    {
        await using var library = await TestLibrary.CreateAsync(postgres);
        var file = DamagedFlac(library, "Hurt/01 broken.flac", 300);
        await library.ScanAsync();
        await CheckAsync(library);
        Assert.Single(await library.Get<IDamagedFiles>().ListAsync(Cancel));

        File.Delete(file);
        library.Add(1, "Hurt/01 broken.flac", 300, "title=Hurt/01 broken.flac", "album=Hurt", "artist=Them");
        await library.ScanAsync();

        Assert.Empty(await library.Get<IDamagedFiles>().ListAsync(Cancel));
        await CheckAsync(library);
        Assert.Empty(await library.Get<IDamagedFiles>().ListAsync(Cancel));
    }

    [Fact]
    public async Task LeavingADamagedFileOutStaysAnsweredThroughARescanUntilTheFileChanges()
    {
        await using var library = await TestLibrary.CreateAsync(postgres);
        var file = DamagedFlac(library, "Hurt/01 broken.flac", 300);
        await library.ScanAsync();
        await CheckAsync(library);
        var damaged = library.Get<IDamagedFiles>();
        var open = Assert.Single(await damaged.ListAsync(Cancel));

        Assert.NotNull(await damaged.LeaveOutAsync(open.Id, Cancel));
        await library.ScanAsync();
        await CheckAsync(library);
        Assert.Empty(await damaged.ListAsync(Cancel));

        var bytes = File.ReadAllBytes(file);
        Array.Fill(bytes, (byte)0xEE, bytes.Length / 2, 300);
        File.WriteAllBytes(file, bytes);
        File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddHours(1));
        await library.ScanAsync();
        await CheckAsync(library);
        Assert.Single(await damaged.ListAsync(Cancel));
    }

    [Fact]
    public async Task TheProbePassReportsItsProgressAsTheProbeStepAndSaysFinishedWhenDone()
    {
        await using var library = await TestLibrary.CreateAsync(postgres);
        library.Add(1, "Hurt/01.flac", 300, "title=One", "album=Hurt", "artist=Them");
        await library.ScanAsync();
        var source = library.Get<LibraryIntegrity>();
        Assert.Equal(JobState.Idle, (await source.GetProgressAsync(Cancel)).Single().State);

        await CheckAsync(library);

        var progress = (await source.GetProgressAsync(Cancel)).Single();
        Assert.Equal(("Probe", JobState.Finished, 1L), (progress.Pass, progress.State, progress.ItemsDone));
        Assert.False(await source.CancelAsync("Probe", Cancel));
    }

    private sealed class Editions : IMusicBrainz
    {
        public int Tracks { get; set; } = 3;
        public bool Unreachable { get; set; }

        public Task<MusicBrainzRelease?> FindReleaseAsync(Guid releaseId, CancellationToken cancellationToken) =>
            Unreachable
                ? throw new MusicBrainzUnavailableException("down")
                : Task.FromResult<MusicBrainzRelease?>(new(
                    releaseId, "Kind", null, null, null, null, null, null, null,
                    [new(1, "CD", null, [.. Enumerable.Range(1, Tracks).Select(track => new MusicBrainzTrack(track, null, "T" + track, 1000, null))])]));

        public Task<KeptArtist?> FindKeptArtistAsync(Guid artistId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<MusicBrainzArtist?> AskArtistAgainAsync(Guid artistId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<MusicBrainzArtist?> FindArtistAsync(Guid artistId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<MusicBrainzWork?> FindWorkAsync(Guid workId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<MusicBrainzReleaseHit>> SearchReleasesAsync(string query, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private static async Task<TestLibrary> LibraryMissingATrackAsync(Postgres postgres)
    {
        var library = await TestLibrary.CreateAsync(postgres);
        library.Add(1, "Miles/Kind/01.flac", 200, "title=One", "album=Kind", "artist=Miles", "track=1", $"musicbrainz_albumid={Release}");
        library.Add(1, "Miles/Kind/03.flac", 210, "title=Three", "album=Kind", "artist=Miles", "track=3", $"musicbrainz_albumid={Release}");
        library.Add(1, "Loose/01.flac", 220, "title=No release", "album=Loose", "artist=Nobody", "track=1");
        await library.ScanAsync();
        return library;
    }

    private static LibraryIncompleteAlbums Albums(TestLibrary library, Editions editions) =>
        new(library.Get<IDbContextFactory<LibraryDbContext>>(), editions);

    [Fact]
    public async Task AnAlbumShortOfItsClaimedEditionNamesWhatIsMissingAndOneWithNoReleaseIsLeftAlone()
    {
        await using var library = await LibraryMissingATrackAsync(postgres);

        var open = Assert.Single(await Albums(library, new Editions()).ListAsync(Cancel));

        Assert.Equal("Kind", open.Title);
        Assert.Equal((2, 3), (open.Held, open.Expected));
        Assert.Equal([2], open.Missing.Select(track => track.Position));
    }

    [Fact]
    public async Task WhereMusicBrainzCannotBeAskedNoAlbumIsCalledIncomplete()
    {
        await using var library = await LibraryMissingATrackAsync(postgres);

        Assert.Empty(await Albums(library, new Editions { Unreachable = true }).ListAsync(Cancel));
    }

    [Fact]
    public async Task AcceptingAnAlbumAsItIsStandsWhileItIsAsShortAsItWasAndNoLonger()
    {
        await using var library = await LibraryMissingATrackAsync(postgres);
        var editions = new Editions();
        var albums = Albums(library, editions);
        var open = Assert.Single(await albums.ListAsync(Cancel));

        var answered = await albums.AcceptAsync(open.Id, Cancel);
        Assert.NotNull(answered);
        Assert.Empty(await albums.ListAsync(Cancel));

        editions.Tracks = 4;
        Assert.Single(await albums.ListAsync(Cancel));
        Assert.Null(await albums.AcceptAsync("no-such-album", Cancel));
    }

    [Fact]
    public async Task TheLibraryCountsTheKindsItSettles()
    {
        await using var library = await LibraryWithADuplicateAsync(postgres);
        library.Add(1, "Loose/Nameless/01.flac", 230, "title=Nameless");
        DamagedFlac(library, "Hurt/01 broken.flac", 300);
        await library.ScanAsync();
        await CheckAsync(library);
        var needs = new LibraryNeeds(
            new LibraryUnidentifiedFolders(library.Get<IDbContextFactory<LibraryDbContext>>(), new Editions(), library.Get<Fonoteca.Library.Writing.IFolderFiling>()),
            library.Get<IDuplicates>(),
            Albums(library, new Editions()),
            library.Get<IDamagedFiles>());

        var counts = NeedsYouCounts.Sum(await needs.CountAsync(Cancel));

        Assert.Equal(
            [1, 1, 0, 0, 1],
            counts.Kinds.Select(kind => kind.Count));
    }
}
