using Fonoteca.Kernel.Events;
using Fonoteca.Kernel.Jobs;
using Fonoteca.Library.Attribution;
using Fonoteca.Library.Index;
using Fonoteca.Sdk.MusicBrainz;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fonoteca.Library.Tests;

public sealed class AttributionTests(Postgres postgres)
{
    private static readonly Guid Album = Guid.Parse("11111111-2222-3333-4444-5555555555aa");
    private static readonly Guid Pressing = Guid.Parse("11111111-2222-3333-4444-5555555555bb");
    private static readonly Guid One = Guid.Parse("aaaaaaaa-0000-4000-8000-000000000001");
    private static readonly Guid Two = Guid.Parse("aaaaaaaa-0000-4000-8000-000000000002");

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static LibraryAttribution Pass(TestLibrary library, FakeMusicBrainz musicBrainz) =>
        new(library.Get<IDbContextFactory<LibraryDbContext>>(), musicBrainz, library.Get<IEventLog>(), NullLogger<LibraryAttribution>.Instance);

    private static Task RunAsync(LibraryAttribution pass) => ((IPassRunner)pass).RunAsync(Cancel);

    private static async Task<List<AttributionRow>> RowsAsync(TestLibrary library)
    {
        await using var context = await library.Get<IDbContextFactory<LibraryDbContext>>().CreateDbContextAsync(Cancel);
        return await context.Attribution.AsNoTracking().ToListAsync(Cancel);
    }

    private static string[] Tags(int track, Guid recording, Guid? release = null) =>
        [$"title=Song {track}", "album=Hurt", "artist=Them", $"track={track}", $"musicbrainz_trackid={recording}", .. release is { } id ? [$"musicbrainz_albumid={id}"] : Array.Empty<string>()];

    private static async Task<TestLibrary> TwoTrackFolderAsync(Postgres postgres)
    {
        var library = await TestLibrary.CreateAsync(postgres);
        library.Add(1, "Them/Hurt/01 one.flac", 300, Tags(1, One, Pressing));
        library.Add(1, "Them/Hurt/02 two.flac", 310, Tags(2, Two, Pressing));
        await library.ScanAsync();
        return library;
    }

    [Fact]
    public async Task AFolderWhoseFilesMatchOnePressingIsAttributedToItAndEachFileIsSeated()
    {
        await using var library = await TwoTrackFolderAsync(postgres);
        var pass = Pass(library, new FakeMusicBrainz());

        await RunAsync(pass);

        var row = Assert.Single(await RowsAsync(library));
        Assert.Equal((Album, Album, Pressing, 1), (row.AlbumGroupId, row.ProposedGroupId, row.ReleaseId, row.EditionsProven));
        Assert.All(row.Files, file => Assert.Equal(AttributionOutcome.Attributed, file.Outcome));
        Assert.Equal([(1, 1), (1, 2)], row.Files.OrderBy(file => file.Track).Select(file => (file.Disc!.Value, file.Track!.Value)));
        Assert.Equal(FolderOrderOutcome.Corroborated, row.Order);
        var told = Assert.Single(library.Told, entry => entry.Source == "Library.Attribute");
        Assert.Equal("Attributed 1 folders: none left as a question", told.Sentence);
    }

    [Fact]
    public async Task ADecidedFolderIsNotAskedAgainUntilItsFilesChange()
    {
        await using var library = await TwoTrackFolderAsync(postgres);
        var musicBrainz = new FakeMusicBrainz();
        var pass = Pass(library, musicBrainz);
        await RunAsync(pass);
        var asked = musicBrainz.Asked;

        await RunAsync(pass);
        Assert.Equal(asked, musicBrainz.Asked);

        var file = Path.Combine(library.Root(1), "Them/Hurt/02 two.flac");
        TestLibrary.Retag(file, Tags(2, One, Pressing));
        File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddMinutes(1));
        await library.ScanAsync();
        await RunAsync(pass);

        Assert.True(musicBrainz.Asked > asked);
        var row = Assert.Single(await RowsAsync(library));
        Assert.Equal(2, row.Files.Count(song => song.RecordingId == One));

        // Two files of one recording cannot fill the pressing's two slots, so the album is claimed and no pressing is.
        Assert.Equal((Album, null), (row.AlbumGroupId, row.ReleaseId));
    }

    [Fact]
    public async Task AReleaseMusicBrainzHasNoRecordOfIsAnAnswerAndTheFolderIsStampedAsAQuestion()
    {
        await using var library = await TwoTrackFolderAsync(postgres);
        var musicBrainz = new FakeMusicBrainz { Known = false };
        var pass = Pass(library, musicBrainz);

        await RunAsync(pass);
        var asked = musicBrainz.Asked;
        await RunAsync(pass);

        var row = Assert.Single(await RowsAsync(library));
        Assert.Null(row.AlbumGroupId);
        Assert.All(row.Files, file => Assert.Equal(AttributionOutcome.NoCandidate, file.Outcome));
        Assert.Equal(asked, musicBrainz.Asked);
        Assert.Contains("1 left as a question", Assert.Single(library.Told, entry => entry.Source == "Library.Attribute").Sentence, StringComparison.Ordinal);
    }

    [Fact]
    public async Task MusicBrainzBeingOutOfReachStampsNothingAndALaterRunDecidesTheFolder()
    {
        await using var library = await TwoTrackFolderAsync(postgres);
        var musicBrainz = new FakeMusicBrainz { Unreachable = true };
        var pass = Pass(library, musicBrainz);

        await RunAsync(pass);

        Assert.Empty(await RowsAsync(library));
        Assert.DoesNotContain(library.Told, entry => entry.Source == "Library.Attribute");

        musicBrainz.Unreachable = false;
        await RunAsync(pass);

        Assert.Equal(Album, Assert.Single(await RowsAsync(library)).AlbumGroupId);
    }

    [Fact]
    public async Task AFolderWithNoTaggedRecordingIsNeverAskedAboutAndAGoneFoldersRowGoes()
    {
        await using var library = await TwoTrackFolderAsync(postgres);
        library.Add(1, "Them/Bare/01.flac", 400, "title=Bare", "album=Bare", "artist=Them");
        await library.ScanAsync();
        var musicBrainz = new FakeMusicBrainz();
        var pass = Pass(library, musicBrainz);
        await RunAsync(pass);
        Assert.Single(await RowsAsync(library));

        Directory.Delete(Path.Combine(library.Root(1), "Them/Hurt"), recursive: true);
        library.Add(1, "Them/Other/01.flac", 500, "title=Other", "album=Other", "artist=Them", $"musicbrainz_trackid={Guid.NewGuid()}");
        await library.ScanAsync();
        await RunAsync(pass);

        var row = Assert.Single(await RowsAsync(library));
        Assert.Null(row.AlbumGroupId);
        Assert.Equal(1, musicBrainz.Asked);
        Assert.Equal(PassState.Finished, PassFlow.Build([.. await pass.GetProgressAsync(Cancel)]).Steps.Single(step => step.Pass == "Attribute").State);
    }

    private sealed class FakeMusicBrainz : IMusicBrainz
    {
        public bool Known { get; init; } = true;

        public bool Unreachable { get; set; }

        public int Asked { get; private set; }

        public Task<MusicBrainzRelease?> FindReleaseAsync(Guid releaseId, CancellationToken cancellationToken)
        {
            Asked++;
            if (Unreachable)
            {
                throw new MusicBrainzUnavailableException("down");
            }

            // Lengths a tone of one second sits within a hundred milliseconds of, and not whole seconds.
            return Task.FromResult<MusicBrainzRelease?>(!Known || releaseId != Pressing ? null : new(
                Pressing, "Hurt", Album, "Album", "Them", "Official", "2020", null, null,
                [new(1, "CD", null, [new(1, "1", "Song 1", 1_040, One), new(2, "2", "Song 2", 1_030, Two)])]));
        }

        public Task<IReadOnlyList<MusicBrainzReleaseHit>> SearchReleasesAsync(string query, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<MusicBrainzArtist?> FindArtistAsync(Guid artistId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<KeptArtist?> FindKeptArtistAsync(Guid artistId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<MusicBrainzArtist?> AskArtistAgainAsync(Guid artistId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<MusicBrainzWork?> FindWorkAsync(Guid workId, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
