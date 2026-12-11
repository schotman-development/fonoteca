using Fonoteca.Library.Browsing;
using Fonoteca.Library.Index;
using Fonoteca.Library.Lists;
using Fonoteca.Library.Playlists;
using Fonoteca.Library.Quality;
using Microsoft.EntityFrameworkCore;

namespace Fonoteca.Library.Tests;

public sealed class PlaylistImprovementTests(Postgres postgres)
{
    private static readonly MusicScope Everything = MusicScope.Everything;

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private sealed class Offers(params BetterQualityOffer[] offers) : IBetterQualityOffers
    {
        public string? AskedBy { get; private set; }

        public Task<IReadOnlyList<BetterQualityOffer>> FindAsync(string accountId, IReadOnlyCollection<string> heldAlbumIds, CancellationToken cancellationToken)
        {
            AskedBy = accountId;
            return Task.FromResult<IReadOnlyList<BetterQualityOffer>>([.. offers.Where(offer => heldAlbumIds.Contains(offer.HeldAlbumId))]);
        }
    }

    private static LibraryPlaylistImprovements Improvements(TestLibrary library, IBetterQualityOffers offers) =>
        new(library.Get<IDbContextFactory<LibraryDbContext>>(), library.Get<ILibraryPlaylists>(), library.Get<ILibraryHeldQuality>(), offers);

    private static async Task<(PlaylistRecord Playlist, Song Alpha)> StartAsync(TestLibrary library, string playlistText)
    {
        library.Add(1, "Ann/One/01.flac", 200, "title=Alpha", "artist=Ann", "album=One", "album_artist=Ann", "track=1");
        library.Add(1, "Bo/Two/01.flac", 400, "title=Gamma", "artist=Bo", "album=Two", "album_artist=Bo", "track=1");
        await library.ScanAsync();
        Directory.CreateDirectory(Path.Combine(library.Root(1), "Playlists"));
        await File.WriteAllTextAsync(Path.Combine(library.Root(1), "Playlists", "Mix.m3u8"), playlistText, Cancel);
        var songs = await library.Get<ILibraryLists>().GetRandomSongsAsync(new RandomSongQuery(10, Everything), Cancel);
        return ((await library.Get<ILibraryPlaylists>().FindAsync("pl-Mix", Everything, Cancel))!, songs.Single(song => song.Title == "Alpha"));
    }

    [Fact]
    public async Task ALineWhoseFileIsGoneIsPointedAtTheSameSongHeldInAnotherFormat()
    {
        await using var library = await TestLibrary.CreateAsync(postgres);
        var (playlist, alpha) = await StartAsync(library, "#EXTM3U\n#EXTINF:1,Ann - Alpha\n../Ann/One/01.mp3\n#EXTINF:1,Nobody - Unheld\n../Nobody/01.mp3\n../Bo/Two/01.flac\n");
        var improvements = Improvements(library, new Offers());

        var found = await improvements.FindAsync(playlist.Summary.Id, "ann", Everything, Cancel);

        var suggestion = Assert.Single(found!.MissingFiles);
        Assert.Equal((0, "MP3", alpha.Id), (suggestion.Position, suggestion.ListedFormat, suggestion.Found.Id));
        Assert.StartsWith("FLAC", suggestion.FoundFormat, StringComparison.Ordinal);

        Assert.Equal(1, await improvements.RelinkMissingFilesAsync(playlist.Summary.Id, Everything, Cancel));

        var after = (await library.Get<ILibraryPlaylists>().FindAsync(playlist.Summary.Id, Everything, Cancel))!;
        Assert.Equal(["Alpha", "Unheld", "Gamma"], after.Lines.Select(line => line.Title));
        Assert.Equal((2, 1), (after.Summary.SongCount, after.Summary.MissingCount));
        Assert.Contains("../Ann/One/01.flac", await File.ReadAllTextAsync(Path.Combine(library.Root(1), "Playlists", "Mix.m3u8"), Cancel), StringComparison.Ordinal);
        Assert.Empty((await improvements.FindAsync(playlist.Summary.Id, "ann", Everything, Cancel))!.MissingFiles);
    }

    [Fact]
    public async Task ARecordingTwiceIsRemovedFromTheSecondPlaceAndTwoSongsOfOneTitleAreLeftAlone()
    {
        await using var library = await TestLibrary.CreateAsync(postgres);
        library.Add(1, "Cy/Three/01.flac", 500, "title=Gamma", "artist=Cy", "album=Three", "album_artist=Cy", "track=1");
        var (playlist, _) = await StartAsync(library, "#EXTM3U\n../Ann/One/01.flac\n../Bo/Two/01.flac\n../Ann/One/01.flac\n");
        await library.ScanAsync();
        var withCy = await library.Get<ILibraryPlaylists>().ChangeAsync(playlist.Summary.Id, Everything, current =>
        {
            var cy = library.Get<ILibraryLists>().GetRandomSongsAsync(new RandomSongQuery(10, Everything), Cancel).Result.Single(song => song.Artist == "Cy");
            return Task.FromResult(new PlaylistChange { Keys = [.. current.Lines.Select(line => line.Key), cy.Id] });
        }, Cancel);
        var improvements = Improvements(library, new Offers());

        var found = await improvements.FindAsync(withCy!.Summary.Id, "ann", Everything, Cancel);
        Assert.Equal([[0, 2]], found!.Duplicates.Select(repeat => repeat.Positions));

        Assert.Equal(1, await improvements.RemoveDuplicatesAsync(withCy.Summary.Id, Everything, Cancel));
        var after = (await library.Get<ILibraryPlaylists>().FindAsync(withCy.Summary.Id, Everything, Cancel))!;
        Assert.Equal(["Alpha", "Gamma", "Gamma"], after.Lines.Select(line => line.Title));
        Assert.Equal(["Ann", "Bo", "Cy"], after.Lines.Select(line => line.Song!.Artist));
    }

    [Fact]
    public async Task BetterQualityIsWhatTheHostSaysAShopSellsOfTheAlbumsInThePlaylistAndNothingIsApplied()
    {
        await using var library = await TestLibrary.CreateAsync(postgres);
        var (playlist, alpha) = await StartAsync(library, "#EXTM3U\n../Ann/One/01.flac\n../Bo/Two/01.flac\n");
        var other = new Offers(
            new BetterQualityOffer(alpha.AlbumId!, "qobuz", "q-1", "FLAC 24/96"),
            new BetterQualityOffer("not-in-the-playlist", "qobuz", "q-2", "FLAC 24/96"));
        var improvements = Improvements(library, other);

        var found = await improvements.FindAsync(playlist.Summary.Id, "ann", Everything, Cancel);

        var suggestion = Assert.Single(found!.BetterQuality);
        Assert.Equal(("One", "qobuz", "q-1", "FLAC 24/96", alpha.AlbumId), (suggestion.Title, suggestion.ProviderId, suggestion.OfferedAlbumId, suggestion.OfferedFormat, suggestion.HeldAlbumId));
        Assert.StartsWith("FLAC", suggestion.HeldFormat, StringComparison.Ordinal);
        Assert.Equal("ann", other.AskedBy);
    }

    [Fact]
    public async Task ASmartPlaylistAndAnUnknownOneHaveNoImprovements()
    {
        await using var library = await TestLibrary.CreateAsync(postgres);
        await StartAsync(library, "#EXTM3U\n");
        var smart = await library.Get<ILibraryPlaylists>().CreateSmartAsync("Smart", SmartRules.Everything, null, Everything, Cancel);
        var improvements = Improvements(library, new Offers());

        Assert.Null(await improvements.FindAsync(smart.Playlist!.Summary.Id, "ann", Everything, Cancel));
        Assert.Null(await improvements.FindAsync("pl-nothing", "ann", Everything, Cancel));
        Assert.Null(await improvements.RelinkMissingFilesAsync("pl-nothing", Everything, Cancel));
        Assert.Null(await improvements.RemoveDuplicatesAsync("pl-nothing", Everything, Cancel));
    }
}
