using Fonoteca.Api.Acquisition;
using Fonoteca.Api.Configuration;
using Fonoteca.Domain.Abstractions;
using Fonoteca.Domain.Acquisition;
using Fonoteca.Download.Contract;
using Fonoteca.Fixtures;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Fonoteca.Integration.Tests;

/// <summary>
/// The disk half of a download against a fake provider and a real temporary
/// directory.
/// </summary>
/// <remarks>
/// Real files, because what is under test is the promise the final filename
/// makes — that it means "complete". No database and no container: nothing here
/// touches the catalogue, which is itself one of the things asserted.
/// </remarks>
public sealed class AlbumFetchTests : IDisposable
{
    private const string DownloadId = "d:1";

    private readonly string _library = Directory.CreateTempSubdirectory("fonoteca-library-").FullName;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AnAlbumLandsUnderArtistThenAlbumThenNumberedTitle()
    {
        var fake = new FakeDownloadProvider { Tracks = [Chain(8)] };

        var result = await FetchAsync(fake);

        Assert.Equal(1, result.Downloaded);
        Assert.Equal("Fleetwood Mac/Rumours/08 The Chain.flac", Assert.Single(result.Tracks).Path);

        // The two-deep shape the matching screen cuts album folders at.
        Assert.True(File.Exists(Path.Combine(_library, "Fleetwood Mac", "Rumours", "08 The Chain.flac")));

        // Nothing may be left half-written under a name that means complete.
        Assert.Empty(Directory.GetFiles(_library, "*.part", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task ABodyShorterThanTheProviderPromisedIsRefusedAndNothingIsKept()
    {
        // The failure this library has already paid for once: a FLAC truncated
        // to a fraction of its bytes reads back at its original duration and
        // 3 kbps, typed lossless. A short file under the final name is worse
        // than no file, because nothing downstream can tell.
        var fake = new FakeDownloadProvider { Tracks = [Chain(8)], ClaimedLength = 9_000_000 };

        var result = await FetchAsync(fake);

        Assert.Equal(0, result.Downloaded);
        Assert.Equal(TrackOutcome.Failed, Assert.Single(result.Tracks).Outcome);
        Assert.Empty(Directory.GetFiles(_library, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task ATrackAlreadyInTheFolderCostsNoRequestAtAll()
    {
        // The resume story, and the assertion is the request COUNT: a track
        // already on disk must not spend a transfer.
        var fake = new FakeDownloadProvider { Tracks = [Chain(8)] };

        await FetchAsync(fake);
        var afterFirst = fake.Count("GET", "/tracks/");

        var again = await FetchAsync(fake);

        Assert.Equal(afterFirst, fake.Count("GET", "/tracks/"));
        Assert.Equal(TrackOutcome.Skipped, Assert.Single(again.Tracks).Outcome);
    }

    [Fact]
    public async Task ATrackAlreadyHeldInAnotherContainerIsStillTheSameTrack()
    {
        // The container is the provider's to choose, so the name alone says
        // whose a file is: a resume must not fetch a second copy in a new one.
        var folder = Path.Combine(_library, "Fleetwood Mac", "Rumours");
        Directory.CreateDirectory(folder);
        await File.WriteAllTextAsync(Path.Combine(folder, "08 The Chain.m4a"), "earlier", Token);

        var fake = new FakeDownloadProvider { Tracks = [Chain(8)] };

        var result = await FetchAsync(fake);

        Assert.Equal(TrackOutcome.Skipped, Assert.Single(result.Tracks).Outcome);
        Assert.Equal(0, fake.Count("GET", "/tracks/"));
    }

    [Fact]
    public async Task AnAlbumFolderHoldingADifferentEditionIsRefusedRatherThanMerged()
    {
        // Artist/Album is not unique across editions, so downloading over an
        // album already held would otherwise produce one directory containing
        // two rips — which every later pass reads as a single very strange
        // album, with nothing able to tell them apart afterwards.
        var folder = Path.Combine(_library, "Fleetwood Mac", "Rumours");
        Directory.CreateDirectory(folder);
        await File.WriteAllTextAsync(Path.Combine(folder, "04 Songbird.flac"), "other edition", Token);

        var fake = new FakeDownloadProvider { Tracks = [Chain(8)] };

        var refused = await Assert.ThrowsAsync<ProviderRejectedException>(() => FetchAsync(fake));

        Assert.Contains("Songbird", refused.Message, StringComparison.Ordinal);

        // Refused before a single track was asked for.
        Assert.Equal(0, fake.Count("GET", "/tracks/"));
    }

    [Fact]
    public async Task OneTrackLandsAloneAndAnUnknownTrackIsRefused()
    {
        var fake = new FakeDownloadProvider
        {
            Tracks = [new("54", 1, 1, "Second Hand News", null, null, null, null, null, true), Chain(8)],
        };

        var result = await FetchAsync(fake, onlyTrackId: "55");

        Assert.Equal("Fleetwood Mac/Rumours/08 The Chain.flac", Assert.Single(result.Tracks).Path);
        Assert.Single(Directory.GetFiles(_library, "*", SearchOption.AllDirectories));

        await Assert.ThrowsAsync<ProviderRejectedException>(() => FetchAsync(fake, onlyTrackId: "999"));
    }

    [Fact]
    public async Task AnAlbumFetchedToReplaceAnotherLandsInTheHiddenArea()
    {
        // The folder it would otherwise land in holds the copy it replaces,
        // which is exactly what the collision check refuses. The replacement
        // area is hidden, so the scan never catalogues it beside that copy.
        var folder = Path.Combine(_library, "Fleetwood Mac", "Rumours");
        Directory.CreateDirectory(folder);
        await File.WriteAllTextAsync(Path.Combine(folder, "08 - The Chain.mp3"), "old copy", Token);

        var fake = new FakeDownloadProvider { Tracks = [Chain(8)] };

        var result = await FetchAsync(fake, replacing: true);

        Assert.Equal(1, result.Downloaded);
        Assert.Equal(
            $"{AlbumFetch.ReplacementArea}/fake-1/08 The Chain.flac",
            Assert.Single(result.Tracks).Path);
        Assert.True(File.Exists(Path.Combine(_library, AlbumFetch.ReplacementArea, "fake-1", "08 The Chain.flac")));
        Assert.True(new DirectoryInfo(Path.Combine(_library, AlbumFetch.ReplacementArea))
            .Attributes.HasFlag(FileAttributes.Hidden));
    }

    [Fact]
    public async Task AnInterruptedDownloadIsToldApartFromAnAlbumToReplace()
    {
        var fake = new FakeDownloadProvider
        {
            Tracks = [Chain(7), new("56", 1, 8, "You Make Loving Fun", null, null, null, null, null, true)],
        };
        var album = (await fake.Client().GetAlbumAsync("1", Token))!;
        var fetch = Fetch();

        var folder = Path.Combine(_library, "Fleetwood Mac", "Rumours");
        Directory.CreateDirectory(folder);

        // One of its own two tracks: an interrupted download, resumed.
        await File.WriteAllTextAsync(Path.Combine(folder, "07 The Chain.flac"), "part one", Token);
        Assert.True(fetch.IsInterrupted("Fleetwood Mac/Rumours", album));

        // Both: a whole album, which a download may replace.
        await File.WriteAllTextAsync(Path.Combine(folder, "08 You Make Loving Fun.flac"), "part two", Token);
        Assert.False(fetch.IsInterrupted("Fleetwood Mac/Rumours", album));

        // The container is the provider's choice, so an MP3 of its own name is
        // its own too: the name says whose a file is.
        File.Delete(Path.Combine(folder, "08 You Make Loving Fun.flac"));
        File.Move(Path.Combine(folder, "07 The Chain.flac"), Path.Combine(folder, "07 The Chain.mp3"));
        Assert.True(fetch.IsInterrupted("Fleetwood Mac/Rumours", album));

        // Anything not its own: somebody's rip, which a download may replace.
        await File.WriteAllTextAsync(Path.Combine(folder, "02 - Dreams.mp3"), "a rip", Token);
        Assert.False(fetch.IsInterrupted("Fleetwood Mac/Rumours", album));
    }

    [Fact]
    public async Task AReplacementLeftAWeekToResumeIsSweptByTheNext()
    {
        var area = Path.Combine(_library, AlbumFetch.ReplacementArea);
        var stale = Path.Combine(area, "stale");
        var fresh = Path.Combine(area, "fresh");

        foreach (var folder in new[] { stale, fresh })
        {
            Directory.CreateDirectory(folder);
            await File.WriteAllTextAsync(Path.Combine(folder, "01 Track.flac"), "part", Token);
        }

        var old = DateTime.UtcNow.AddDays(-8);
        File.SetLastWriteTimeUtc(Path.Combine(stale, "01 Track.flac"), old);
        Directory.SetLastWriteTimeUtc(stale, old);

        await FetchAsync(new FakeDownloadProvider { Tracks = [Chain(8)] }, replacing: true);

        Assert.False(Directory.Exists(stale));
        Assert.True(Directory.Exists(fresh));
    }

    [Fact]
    public async Task ReDownloadingTheSameAlbumIsNotACollision()
    {
        // The collision check must not break resume. A folder holding only
        // files this album would produce is an interrupted download, not a
        // second edition, and every one of them is skipped for a stat.
        var fake = new FakeDownloadProvider { Tracks = [Chain(8)] };
        await FetchAsync(fake);

        var again = await FetchAsync(fake);

        Assert.Equal(TrackOutcome.Skipped, Assert.Single(again.Tracks).Outcome);
    }

    [Fact]
    public async Task ARefusalThatIsNotAboutOneTrackAbandonsTheAlbumOnTheFirstOne()
    {
        // Measured on a real 178-track box set: a wrong app secret produced 178
        // identical "Invalid Request Signature" failures, one per second, over
        // three minutes — then a page reporting 178 individually unavailable
        // tracks. The cause was one setting, invisible in the noise.
        //
        // The assertion is the request COUNT: it must give up on the first.
        var fake = new FakeDownloadProvider();
        fake.Rejected.UnionWith(["55", "56"]);

        var refused = await Assert.ThrowsAsync<ProviderRejectedException>(() => FetchAsync(fake));

        // The message has to say what the provider said, so somebody can act.
        Assert.Contains("authentication", refused.Message, StringComparison.Ordinal);
        Assert.Equal(1, fake.Count("GET", "/tracks/"));
        Assert.Empty(Directory.GetFiles(_library, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task ATrackTheProviderDoesNotOfferIsSkippedAndTheAlbumCarriesOn()
    {
        // The other half of the same split, and the reason it cannot be an
        // exception: this is the ordinary outcome for a compilation, exactly as
        // "AcoustID has never heard this" is ordinary for a bootleg.
        var fake = new FakeDownloadProvider();
        fake.NotOffered.Add("55");

        var result = await FetchAsync(fake);

        var skipped = result.Tracks.Single(track => track.TrackId == "55");
        Assert.Equal(TrackOutcome.Skipped, skipped.Outcome);
        Assert.Contains("TrackRestrictedByRights", skipped.Detail, StringComparison.Ordinal);
        Assert.Equal(1, result.Downloaded);
    }

    [Fact]
    public async Task AFormatThatIsNotAudioIsRefusedForThatTrackAlone()
    {
        // A provider is somebody else's program: an extension it names is data,
        // and one the library does not catalogue never becomes a file name.
        var fake = new FakeDownloadProvider(extension: "exe") { Tracks = [Chain(8)] };

        var result = await FetchAsync(fake);

        Assert.Equal(TrackOutcome.Failed, Assert.Single(result.Tracks).Outcome);
        Assert.Empty(Directory.GetFiles(_library, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task ATitleThatIsAPathNeverLeavesTheLibrary()
    {
        var fake = new FakeDownloadProvider
        {
            Tracks = [new("55", 1, 1, "../../../escape", null, null, null, null, null, true)],
        };

        var result = await FetchAsync(fake);

        Assert.Equal(1, result.Downloaded);

        var outside = Directory.GetFiles(Path.GetDirectoryName(_library)!, "*escape*", SearchOption.TopDirectoryOnly);
        Assert.Empty(outside);
        Assert.All(
            Directory.GetFiles(_library, "*", SearchOption.AllDirectories),
            file => Assert.StartsWith(_library + Path.DirectorySeparatorChar, file, StringComparison.Ordinal));
    }

    public void Dispose()
    {
        if (Directory.Exists(_library)) Directory.Delete(_library, recursive: true);
    }

    private static TrackBody Chain(int position) =>
        new("55", 1, position, "The Chain", null, null, null, null, null, true);

    private AlbumFetch Fetch() =>
        new(
            Options.Create(new FonotecaOptions { LibraryPath = _library }),
            new SystemClock(),
            NullLogger<AlbumFetch>.Instance);

    private async Task<AlbumDownload> FetchAsync(
        FakeDownloadProvider fake,
        bool replacing = false,
        string? onlyTrackId = null)
    {
        var provider = fake.Client();
        var album = (await provider.GetAlbumAsync("1", Token))!;
        var status = (await provider.StatusAsync(DownloadId, Token))!;

        return await Fetch().FetchAsync(provider, DownloadId, status, album, replacing, onlyTrackId, Token);
    }
}
