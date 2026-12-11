using Fonoteca.Library.Browsing;
using Fonoteca.Library.Catalogue;

namespace Fonoteca.Library.Tests;

public sealed class ArtistCatalogueTests(Postgres postgres)
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static void Song(TestLibrary library, int root, int pitch, string artist, string album, string genre, string? albumArtist = null) =>
        library.Add(root, $"{artist}/{album}/{pitch}.flac", pitch, $"title=Song {pitch}", $"album={album}", $"artist={artist}",
            $"album_artist={albumArtist ?? artist}", $"genre={genre}");

    private static async Task<TestLibrary> LibraryAsync(Postgres postgres)
    {
        var library = await TestLibrary.CreateAsync(postgres, roots: 2);
        var pitch = 200;
        foreach (var genre in new[] { "Jazz", "Jazz", "jazz", "Cool Jazz", "Cool Jazz", "Bop", "Blues" })
        {
            Song(library, 1, pitch += 10, "Miles Davis", "Kind of Blue", genre);
        }

        Song(library, 1, 700, "Miles Davis", "Second", "Jazz");
        library.Add(1, "Miles Davis/Kind of Blue/guest.flac", 800, "title=Guest", "album=Kind of Blue", "artist=Bill Evans Trio",
            "album_artist=Miles Davis", "genre=Jazz");
        Song(library, 1, 900, "Björk", "Debut", "Pop");
        Song(library, 2, 910, "Hidden", "Hidden", "Rock");
        await library.ScanAsync();
        return library;
    }

    [Fact]
    public async Task ArtistsAreListedWithTheirTopThreeGenresAlbumCountAndWhetherTheyAreFollowedByFoldedName()
    {
        await using var library = await LibraryAsync(postgres);
        var artists = library.Get<ILibraryArtists>();

        var page = await artists.GetListAsync(new ArtistListQuery(new MusicScope([1]), ["MILES DAVIS", "bjork"]), Cancel);

        Assert.Equal(["Björk", "Miles Davis"], page.Items.Where(entry => entry.Artist.AlbumCount > 0).Select(entry => entry.Artist.Name));
        var miles = page.Items.Single(entry => entry.Artist.Name == "Miles Davis");
        Assert.Equal(["Jazz", "Cool Jazz", "Blues"], miles.Genres);
        Assert.Equal(2, miles.Artist.AlbumCount);
        Assert.True(miles.IsFollowed);
        Assert.True(page.Items.Single(entry => entry.Artist.Name == "Björk").IsFollowed);
        Assert.False(page.Items.Single(entry => entry.Artist.Name == "Bill Evans Trio").IsFollowed);
    }

    [Fact]
    public async Task TheScopeSwitchSeparatesAlbumArtistsFromEverybodyAndFollowedFromTheRest()
    {
        await using var library = await LibraryAsync(postgres);
        var artists = library.Get<ILibraryArtists>();
        var scope = new MusicScope([1]);

        var everybody = await artists.GetListAsync(new ArtistListQuery(scope, ["Miles Davis"]) { Show = ArtistShow.All }, Cancel);
        var billed = await artists.GetListAsync(new ArtistListQuery(scope, ["Miles Davis"]) { Show = ArtistShow.AlbumArtists }, Cancel);
        var following = await artists.GetListAsync(new ArtistListQuery(scope, ["miles davis", "Nobody Held"]) { Show = ArtistShow.Following }, Cancel);

        Assert.Contains("Bill Evans Trio", everybody.Items.Select(entry => entry.Artist.Name));
        Assert.DoesNotContain("Bill Evans Trio", billed.Items.Select(entry => entry.Artist.Name));
        Assert.Equal(2, billed.Total);
        Assert.Equal(["Miles Davis"], following.Items.Select(entry => entry.Artist.Name));
        Assert.Equal(1, following.Total);
    }

    [Fact]
    public async Task TheListIsFilteredSortedAndPagedWithTheTotalOfTheWholeList()
    {
        await using var library = await LibraryAsync(postgres);
        var artists = library.Get<ILibraryArtists>();
        var scope = new MusicScope([1]);

        var byName = await artists.GetListAsync(new ArtistListQuery(scope, []) { Show = ArtistShow.AlbumArtists }, Cancel);
        var mostAlbums = await artists.GetListAsync(new ArtistListQuery(scope, []) { Show = ArtistShow.AlbumArtists, Sort = ArtistSort.MostAlbums }, Cancel);
        var matching = await artists.GetListAsync(new ArtistListQuery(scope, []) { Text = "bjork" }, Cancel);
        var paged = await artists.GetListAsync(new ArtistListQuery(scope, []) { Show = ArtistShow.AlbumArtists, Offset = 1, Count = 1 }, Cancel);

        Assert.Equal(["Björk", "Miles Davis"], byName.Items.Select(entry => entry.Artist.Name));
        Assert.Equal(["Miles Davis", "Björk"], mostAlbums.Items.Select(entry => entry.Artist.Name));
        Assert.Equal(["Björk"], matching.Items.Select(entry => entry.Artist.Name));
        Assert.Equal(["Miles Davis"], paged.Items.Select(entry => entry.Artist.Name));
        Assert.Equal(2, paged.Total);
    }

    [Fact]
    public async Task AnArtistInAnotherRootIsNeitherListedNorOpenedAndOneInScopeOpensWithItsAlbums()
    {
        await using var library = await LibraryAsync(postgres);
        var artists = library.Get<ILibraryArtists>();
        var all = await artists.GetListAsync(new ArtistListQuery(MusicScope.Everything, []), Cancel);
        var hidden = all.Items.Single(entry => entry.Artist.Name == "Hidden").Artist.Id;
        var miles = all.Items.Single(entry => entry.Artist.Name == "Miles Davis").Artist.Id;

        Assert.DoesNotContain("Hidden", (await artists.GetListAsync(new ArtistListQuery(new MusicScope([1]), []), Cancel)).Items.Select(entry => entry.Artist.Name));
        Assert.Null(await artists.FindAsync(hidden, new MusicScope([1]), [], Cancel));
        var record = (await artists.FindAsync(miles, new MusicScope([1]), ["miles davis"], Cancel))!;

        Assert.True(record.Entry.IsFollowed);
        Assert.Equal(["Jazz", "Cool Jazz", "Blues"], record.Entry.Genres);
        Assert.Equal(["Kind of Blue", "Second"], record.Albums.Select(album => album.Name).Order());
        Assert.All(record.Albums, album => Assert.StartsWith("FLAC", album.Format, StringComparison.Ordinal));
    }
}
