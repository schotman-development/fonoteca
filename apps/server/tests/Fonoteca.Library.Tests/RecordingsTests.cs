using Fonoteca.Library.Browsing;

namespace Fonoteca.Library.Tests;

public sealed class RecordingsTests(Postgres postgres)
{
    private const string Recording = "30d08f4c-d825-4ae1-b79c-44242cddd7c0";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ARecordingIsFoundOnTheSongAddedFirstWhereSeveralHoldIt()
    {
        await using var library = await TestLibrary.CreateAsync(postgres);
        library.Add(1, "Band/Album/01.flac", 200, "title=First", $"musicbrainz_trackid={Recording.ToUpperInvariant()}");
        library.Add(1, "Band/Other/01.flac", 300, "title=Untagged");
        await library.ScanAsync();
        library.Add(1, "Band/Best of/01.flac", 400, "title=Again", $"musicbrainz_trackid={Recording}");
        await library.ScanAsync();

        var found = await library.Get<ILibraryRecordings>().FindSongsAsync([Recording.ToUpperInvariant(), "none"], Cancel);

        var song = Assert.Single(found);
        Assert.Equal(Recording, song.Key);
        var first = (await library.Get<ILibraryCatalogue>().FindSongAsync(song.Value.SongId, MusicScope.Everything, Cancel))!;
        Assert.Equal("First", first.Title);
    }

    [Fact]
    public async Task AnArtistIsFoundByItsMusicBrainzIdAndItsSongsByBothIdAndName()
    {
        const string artistId = "b10bbbfc-cf9e-42e0-be17-e2c3e1d2600d";
        await using var library = await TestLibrary.CreateAsync(postgres);
        library.Add(1, "Band/Album/01.flac", 200, "title=One", "album=Album", "artist=The Band", "album_artist=The Band",
            $"musicbrainz_artistid={artistId.ToUpperInvariant()}");
        library.Add(1, "Band/Album/02.flac", 300, "title=Two", "album=Album", "artist=The Band", "album_artist=The Band");
        library.Add(1, "Other/Album/01.flac", 400, "title=Three", "album=Other", "artist=Somebody", "album_artist=Somebody");
        await library.ScanAsync();
        var band = Assert.Single(await library.Get<ILibraryCatalogue>().GetArtistsAsync(MusicScope.Everything, Cancel), artist => artist.Name == "The Band");

        var found = await library.Get<ILibraryRecordings>().FindArtistIdsAsync([artistId.ToUpperInvariant(), "none"], MusicScope.Everything, Cancel);
        Assert.Empty(await library.Get<ILibraryRecordings>().FindArtistIdsAsync([artistId], new MusicScope([2]), Cancel));
        Assert.Single(await library.Get<ILibraryRecordings>().FindArtistIdsAsync([artistId], new MusicScope([1]), Cancel));
        var lists = library.Get<Lists.ILibraryLists>();
        var byId = await lists.GetSongIdsByArtistAsync(band.Id, MusicScope.Everything, Cancel);
        var byName = await lists.GetSongIdsByArtistNameAsync("the band", MusicScope.Everything, Cancel);

        Assert.Equal(band.Id, Assert.Single(found).Value);
        Assert.Equal(artistId, Assert.Single(found).Key);
        Assert.Equal(2, byId.Count);
        Assert.Equal(byId.Order(), byName.Order());
        Assert.Empty(await lists.GetSongIdsByArtistAsync(band.Id, new MusicScope([2]), Cancel));
    }

    [Fact]
    public async Task AnArtistIdStatedOnlyInOtherFoldersIsNotTheReadersToLearn()
    {
        const string artistId = "b10bbbfc-cf9e-42e0-be17-e2c3e1d2600d";
        await using var library = await TestLibrary.CreateAsync(postgres, roots: 2);
        library.Add(1, "Band/Album/01.flac", 200, "title=One", "album=Album", "artist=The Band", "album_artist=The Band");
        library.Add(2, "Band/Other/01.flac", 300, "title=Two", "album=Other", "artist=The Band", "album_artist=The Band",
            $"musicbrainz_artistid={artistId}");
        await library.ScanAsync();
        var recordings = library.Get<ILibraryRecordings>();

        Assert.Empty(await recordings.FindArtistIdsAsync([artistId], new MusicScope([1]), Cancel));
        Assert.Single(await recordings.FindArtistIdsAsync([artistId], new MusicScope([2]), Cancel));
    }

    [Fact]
    public async Task AnArtistIsDescribedOnlyByTheFoldersOfTheReader()
    {
        const string artistId = "b10bbbfc-cf9e-42e0-be17-e2c3e1d2600d";
        await using var library = await TestLibrary.CreateAsync(postgres, roots: 2);
        library.Add(1, "Prince/Album/01.flac", 200, "title=One", "album=Album", "artist=Prince", "album_artist=Prince");
        library.Add(2, "Symbol/Album/01.flac", 300, "title=Two", "album=Other", "artist=Love Symbol", "album_artist=Love Symbol",
            "composer=Prince", $"musicbrainz_artistid={artistId}");
        library.Add(2, "Symbol/Album/02.flac", 400, "title=Three", "album=Other", "artist=Love Symbol", "album_artist=Love Symbol",
            $"musicbrainz_artistid={artistId}");
        await library.ScanAsync();
        var catalogue = library.Get<ILibraryCatalogue>();

        var first = Assert.Single(await catalogue.GetArtistsAsync(new MusicScope([1]), Cancel));
        var second = Assert.Single(await catalogue.GetArtistsAsync(new MusicScope([2]), Cancel), artist => artist.Name == "Love Symbol");

        Assert.Equal("Prince", first.Name);
        Assert.Null(first.MusicBrainzId);
        Assert.Equal(["albumartist", "artist"], first.Roles);
        Assert.Equal(artistId, second.MusicBrainzId);

        var search = library.Get<Search.ILibrarySearch>();
        Assert.Empty(await search.SearchArtistsAsync(new Search.SearchQuery("Love Symbol", 0, 10, new MusicScope([1])), Cancel));
        Assert.Equal("Prince", Assert.Single(await search.SearchArtistsAsync(new Search.SearchQuery("prin", 0, 10, new MusicScope([1])), Cancel)).Name);
    }
}
