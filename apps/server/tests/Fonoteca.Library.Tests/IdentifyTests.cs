using Fonoteca.Library.Identify;
using Fonoteca.Library.Index;
using Fonoteca.Library.Organise;
using Fonoteca.Library.Writing;
using Fonoteca.Sdk.MusicBrainz;
using Microsoft.EntityFrameworkCore;

namespace Fonoteca.Library.Tests;

public sealed class IdentifyTests(Postgres postgres)
{
    private static readonly Guid Release = Guid.Parse("11111111-2222-3333-4444-5555555555cd");

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static async Task<TestLibrary> LibraryWithAFolderAsync(Postgres postgres, int files = 3)
    {
        var library = await TestLibrary.CreateAsync(postgres);
        for (var track = 1; track <= files; track++)
        {
            library.Add(1, $"Downloads/Blues disc 2/{track:00}.flac", 200 + track * 10, $"title=song {track}", "artist=Joe", $"track={track}", "disc=2");
        }

        library.Add(1, "Miles/Kind/01.flac", 500, "title=So What", "album=Kind", "artist=Miles");
        await library.ScanAsync();
        return library;
    }

    private static LibraryUnidentifiedFolders Folders(TestLibrary library, Releases releases) =>
        new(library.Get<IDbContextFactory<LibraryDbContext>>(), releases, library.Get<IFolderFiling>());

    [Fact]
    public async Task AFolderOfSongsNoAlbumHoldsIsAskedAboutWithWhatItsFilesSayAndAFolderOfAnAlbumIsNot()
    {
        await using var library = await LibraryWithAFolderAsync(postgres);
        var folders = Folders(library, new Releases());

        var open = Assert.Single(await folders.ListAsync(Cancel));

        Assert.Equal("Downloads/Blues disc 2", open.Path);
        Assert.Equal((3, null, "Joe", 2), (open.FileCount, open.Album, open.Artist, open.Disc));
        Assert.InRange(open.Duration!.Value.TotalSeconds, 2.9, 3.3);
        Assert.False(open.HasMusicBrainzId);
        Assert.StartsWith("FLAC", open.Format);
        Assert.Equal(1, await folders.CountAsync(Cancel));
    }

    [Fact]
    public async Task TheFolderIsLaidBesideTheChosenDiscAndTheFilesThatFitAreCounted()
    {
        await using var library = await LibraryWithAFolderAsync(postgres);
        var folders = Folders(library, new Releases());
        var open = (await folders.ListAsync(Cancel)).Single();

        var comparison = await folders.CompareAsync(open.Id, Release, null, Cancel);

        Assert.NotNull(comparison);
        Assert.Equal(2, comparison.Disc);
        Assert.Equal((3, 2), (comparison.FileCount, comparison.FitCount));
        Assert.Equal([0, 2], comparison.Discs.Select(disc => disc.FitCount).Order());
        Assert.Equal([true, true, false], comparison.Seats.Select(seat => seat.Fits));
        Assert.Equal(("B.B. King's Blues Summit 100", 2026, 2), (comparison.Release.Title, comparison.Release.Year, comparison.Release.DiscCount));
    }

    [Fact]
    public async Task APlanAsksNothingToBeWrittenAndNamesTheNewFolder()
    {
        await using var library = await LibraryWithAFolderAsync(postgres);
        var folders = Folders(library, new Releases());
        var open = (await folders.ListAsync(Cancel)).Single();

        var plan = await folders.PlanAsync(open.Id, new(Release, 2, []), Cancel);

        Assert.Equal("Downloads/Blues disc 2", plan!.FromFolder);
        Assert.Equal("Joe Bonamassa/B.B. King's Blues Summit 100 (2026)/Disc 2", plan.ToFolder);
        Assert.Equal(3, plan.Titles.Count);
        Assert.True(File.Exists(Path.Combine(library.Root(1), "Downloads/Blues disc 2/01.flac")));
    }

    [Fact]
    public async Task AReleaseDiscOrFileThatDoesNotExistIsRefusedAndNothingIsKept()
    {
        await using var library = await LibraryWithAFolderAsync(postgres);
        var folders = Folders(library, new Releases());
        var open = (await folders.ListAsync(Cancel)).Single();

        Assert.Equal(FilingRefusal.UnknownRelease, (await Assert.ThrowsAsync<FilingRefusedException>(() => folders.FileAsync(open.Id, new(Guid.NewGuid(), 2, []), Cancel))).Refusal);
        Assert.Equal(FilingRefusal.UnknownDisc, (await Assert.ThrowsAsync<FilingRefusedException>(() => folders.FileAsync(open.Id, new(Release, 5, []), Cancel))).Refusal);
        Assert.Equal(FilingRefusal.UnknownFile, (await Assert.ThrowsAsync<FilingRefusedException>(() => folders.FileAsync(open.Id, new(Release, 2, ["nothing"]), Cancel))).Refusal);
        Assert.Equal(1, await folders.CountAsync(Cancel));
    }

    [Fact]
    public async Task MusicBrainzBeingDownIsARefusalNotAnEmptyAnswer()
    {
        await using var library = await LibraryWithAFolderAsync(postgres);
        var folders = Folders(library, new Releases { Unreachable = true });
        var open = (await folders.ListAsync(Cancel)).Single();

        Assert.Equal(FilingRefusal.MusicBrainzUnavailable, (await Assert.ThrowsAsync<FilingRefusedException>(() => folders.CompareAsync(open.Id, Release, null, Cancel))).Refusal);
        Assert.Equal(FilingRefusal.MusicBrainzUnavailable, (await Assert.ThrowsAsync<FilingRefusedException>(() => folders.SearchReleasesAsync(open.Id, "blues", Cancel))).Refusal);
    }

    [Fact]
    public async Task FilingIsRefusedWhileAFileHasNoTrackUntilAPersonLeavesItOut()
    {
        await using var library = await LibraryWithAFolderAsync(postgres, files: 4);
        var folders = Folders(library, new Releases());
        var open = (await folders.ListAsync(Cancel)).Single();
        var extra = (await folders.CompareAsync(open.Id, Release, 2, Cancel))!.Seats.Single(seat => seat.Track is null).File.Id;

        var refused = await Assert.ThrowsAsync<FilingRefusedException>(() => folders.FileAsync(open.Id, new(Release, 2, []), Cancel));
        Assert.Equal(FilingRefusal.FilesWithoutTrack, refused.Refusal);
        Assert.Equal(1, await folders.CountAsync(Cancel));

        Assert.NotNull(await folders.FileAsync(open.Id, new(Release, 2, [extra]), Cancel));
        Assert.Equal(0, await folders.CountAsync(Cancel));
    }

    [Fact]
    public async Task FilingIsKeptThroughARescanAndAFileArrivingAsksAgain()
    {
        await using var library = await LibraryWithAFolderAsync(postgres);
        var folders = Folders(library, new Releases());
        var open = (await folders.ListAsync(Cancel)).Single();

        var answered = await folders.FileAsync(open.Id, new(Release, 2, []), Cancel);
        await library.ScanAsync();
        Assert.Empty(await folders.ListAsync(Cancel));
        library.Add(1, "Downloads/Blues disc 2/04.flac", 260, "title=song 4", "artist=Joe", "track=4", "disc=2");
        await library.ScanAsync();

        Assert.Null(answered!.NextId);
        Assert.Equal(open.Id, Assert.Single(await folders.ListAsync(Cancel)).Id);
    }

    [Fact]
    public async Task FilingWritesTheReleasesTagsThroughThePlannerAndMovesTheFolderToItsPlace()
    {
        await using var library = await LibraryWithAFolderAsync(postgres);
        var folders = Folders(library, new Releases());
        var open = (await folders.ListAsync(Cancel)).Single();

        await folders.FileAsync(open.Id, new(Release, 2, []), Cancel);
        await library.ScanAsync();

        var moved = Path.Combine(library.Root(1), "Joe Bonamassa/B.B. King's Blues Summit 100 (2026)/Disc 2/01.flac");
        Assert.True(File.Exists(moved));
        Assert.False(Directory.Exists(Path.Combine(library.Root(1), "Downloads/Blues disc 2")));
        var tags = AtlTags.Read(moved);
        Assert.Equal(["B.B. King's Blues Summit 100"], tags.Get(TagField.Album));
        Assert.Equal(["Joe Bonamassa"], tags.Get(TagField.AlbumArtist));
        Assert.Equal(["2026"], tags.Get(TagField.Date));
        Assert.Equal(["2"], tags.Get(TagField.Disc));
        Assert.Equal(Release.ToString(), Assert.Single(tags.Get(TagField.ReleaseId)));
        Assert.Empty(await folders.ListAsync(Cancel));
    }

    [Fact]
    public async Task WithWritesOffFilingIsKeptAsADryRunAndWritingItAgainLaterDoesTheWork()
    {
        await using var library = await LibraryWithAFolderAsync(postgres);
        library.FileWritesAllowed = false;
        var folders = Folders(library, new Releases());
        var open = (await folders.ListAsync(Cancel)).Single();

        await folders.FileAsync(open.Id, new(Release, 2, []), Cancel);

        Assert.True(File.Exists(Path.Combine(library.Root(1), "Downloads/Blues disc 2/01.flac")));
        Assert.Empty(await folders.ListAsync(Cancel));
        library.FileWritesAllowed = true;
        var written = await folders.WriteFiledAsync(open.Id, Cancel);
        await library.ScanAsync();

        Assert.Equal(WriteOutcome.Written, written!.Tags.Outcome);
        Assert.Equal("Joe Bonamassa/B.B. King's Blues Summit 100 (2026)/Disc 2", written.MovedTo);
        Assert.True(File.Exists(Path.Combine(library.Root(1), "Joe Bonamassa/B.B. King's Blues Summit 100 (2026)/Disc 2/01.flac")));
    }

    [Fact]
    public async Task AFolderWithAFileLeftOutKeepsItsPlaceAndAPlaceAlreadyTakenRefusesBeforeAnythingIsWritten()
    {
        await using var library = await LibraryWithAFolderAsync(postgres, files: 4);
        var folders = Folders(library, new Releases());
        var open = (await folders.ListAsync(Cancel)).Single();
        var extra = (await folders.CompareAsync(open.Id, Release, 2, Cancel))!.Seats.Single(seat => seat.Track is null).File.Id;

        await folders.FileAsync(open.Id, new(Release, 2, [extra]), Cancel);

        Assert.True(File.Exists(Path.Combine(library.Root(1), "Downloads/Blues disc 2/01.flac")));
        Assert.Equal(["B.B. King's Blues Summit 100"], AtlTags.Read(Path.Combine(library.Root(1), "Downloads/Blues disc 2/01.flac")).Get(TagField.Album));
    }

    [Fact]
    public async Task APlaceAlreadyTakenRefusesTheFilingBeforeAnyTagIsWrittenAndTheFolderStaysAQuestion()
    {
        await using var library = await LibraryWithAFolderAsync(postgres);
        Directory.CreateDirectory(Path.Combine(library.Root(1), "Joe Bonamassa/B.B. King's Blues Summit 100 (2026)/Disc 2"));
        var folders = Folders(library, new Releases());
        var open = (await folders.ListAsync(Cancel)).Single();

        var refused = await Assert.ThrowsAsync<FileManagerRefusedException>(() => folders.FileAsync(open.Id, new(Release, 2, []), Cancel));

        Assert.Equal(ManageRefusal.Exists, refused.Refusal);
        Assert.Empty(AtlTags.Read(Path.Combine(library.Root(1), "Downloads/Blues disc 2/01.flac")).Get(TagField.Album));
        Assert.Equal(1, await folders.CountAsync(Cancel));
    }

    [Fact]
    public async Task NotAnAlbumIsKeptThroughARescanAndAnUnknownFolderIsNotOpen()
    {
        await using var library = await LibraryWithAFolderAsync(postgres);
        var folders = Folders(library, new Releases());
        var open = (await folders.ListAsync(Cancel)).Single();

        Assert.NotNull(await folders.RefuseAsync(open.Id, Cancel));
        await library.ScanAsync();

        Assert.Empty(await folders.ListAsync(Cancel));
        Assert.Null(await folders.RefuseAsync(open.Id, Cancel));
        Assert.Null(await folders.CompareAsync("fo-nothing", Release, null, Cancel));
        Assert.Null(await folders.SearchReleasesAsync("fo-nothing", null, Cancel));
    }

    [Fact]
    public async Task SkippingGivesTheNextFolderAndKeepsTheFolderOpenAndThePagerStaysByIdAfterAnAnswer()
    {
        await using var library = await LibraryWithAFolderAsync(postgres);
        library.Add(1, "Downloads/Zed/01.flac", 600, "title=Z", "artist=Zed");
        await library.ScanAsync();
        var folders = Folders(library, new Releases());
        var both = await folders.ListAsync(Cancel);

        var skipped = await folders.SkipAsync(both[0].Id, Cancel);
        var place = await folders.FindAsync(both[1].Id, Cancel);
        await folders.RefuseAsync(both[0].Id, Cancel);
        var after = await folders.FindAsync(both[1].Id, Cancel);

        Assert.Equal(both[1].Id, skipped!.NextId);
        Assert.Equal((2, 2, both[0].Id, null), (place!.Position, place.Total, place.PreviousId, place.NextId));
        Assert.Equal((1, 1, null), (after!.Position, after.Total, after.PreviousId));
        Assert.Null(await folders.SkipAsync("fo-nothing", Cancel));
    }

    [Fact]
    public async Task WithNoWordsTheSearchIsWhatTheFilesTagAndAReleaseIdIsLookedUpNotSearched()
    {
        await using var library = await LibraryWithAFolderAsync(postgres);
        var releases = new Releases();
        var folders = Folders(library, releases);
        var open = (await folders.ListAsync(Cancel)).Single();

        await folders.SearchReleasesAsync(open.Id, null, Cancel);
        await folders.SearchReleasesAsync(open.Id, "blues summit", Cancel);
        var byId = await folders.SearchReleasesAsync(open.Id, Release.ToString(), Cancel);

        Assert.Equal(["(release:blues OR artist:blues) AND (release:summit OR artist:summit)"], releases.Queries);
        Assert.Equal(Release, Assert.Single(byId!).Id);
        Assert.Equal(4, byId![0].TrackCount);
    }

    private sealed class Releases : IMusicBrainz
    {
        public bool Unreachable { get; init; }

        public List<string> Queries { get; } = [];

        public Task<MusicBrainzRelease?> FindReleaseAsync(Guid releaseId, CancellationToken cancellationToken)
        {
            if (Unreachable)
            {
                throw new MusicBrainzUnavailableException("down");
            }

            return Task.FromResult<MusicBrainzRelease?>(releaseId != Release ? null : new(
                Release, "B.B. King's Blues Summit 100", null, null, "Joe Bonamassa", null, "2026-01-23", null, null,
                [
                    new(1, "CD", null, [new(1, "1", "Other", 400_000, null)]),
                    new(2, "CD", null, [Track(1, 1_000), Track(2, 1_500), Track(3, 30_000)]),
                ]));
        }

        public Task<IReadOnlyList<MusicBrainzReleaseHit>> SearchReleasesAsync(string query, CancellationToken cancellationToken)
        {
            if (Unreachable)
            {
                throw new MusicBrainzUnavailableException("down");
            }

            Queries.Add(query);
            return Task.FromResult<IReadOnlyList<MusicBrainzReleaseHit>>([]);
        }

        public Task<KeptArtist?> FindKeptArtistAsync(Guid artistId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<MusicBrainzArtist?> AskArtistAgainAsync(Guid artistId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<MusicBrainzArtist?> FindArtistAsync(Guid artistId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<MusicBrainzWork?> FindWorkAsync(Guid workId, CancellationToken cancellationToken) => throw new NotSupportedException();

        private static MusicBrainzTrack Track(int position, int length) => new(position, null, "song " + position, length, null);
    }
}
