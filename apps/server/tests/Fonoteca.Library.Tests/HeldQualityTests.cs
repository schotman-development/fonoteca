using Fonoteca.Library.Browsing;
using Fonoteca.Library.Catalogue;
using Fonoteca.Library.Quality;

namespace Fonoteca.Library.Tests;

public sealed class HeldQualityTests(Postgres postgres)
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static async Task<TestLibrary> LibraryWithAnMp3AndACdAlbumAsync(Postgres postgres)
    {
        var library = await TestLibrary.CreateAsync(postgres, roots: 2);
        library.Add(1, "Larkin/Kin/01.mp3", 300, "title=Kin", "album=Kin", "artist=Larkin Poe", "album_artist=Larkin Poe", "date=2014");
        library.Add(1, "Larkin/Kin/02.mp3", 310, "title=Wanted", "album=Kin", "artist=Larkin Poe", "album_artist=Larkin Poe", "date=2014");
        library.Add(1, "Miles/Kind of Blue/01.flac", 200, "title=So What", "album=Kind of Blue", "artist=Miles Davis", "album_artist=Miles Davis");
        library.Add(2, "Other/Hidden/01.mp3", 600, "title=Hidden", "album=Hidden", "artist=Other", "album_artist=Other");
        await library.ScanAsync();
        return library;
    }

    [Fact]
    public async Task OnlyAlbumsBelowHiResInTheScopeAreOffered()
    {
        await using var library = await LibraryWithAnMp3AndACdAlbumAsync(postgres);
        var held = library.Get<ILibraryHeldQuality>();

        var inRootOne = await held.FindAsync(await held.GetAlbumIdsBelowHiResAsync(new MusicScope([1]), Cancel), new MusicScope([1]), Cancel);

        Assert.Equal(["Kin", "Kind of Blue"], inRootOne.Select(album => album.Title).Order());
        Assert.Equal(3, (await held.GetAlbumIdsBelowHiResAsync(MusicScope.Everything, Cancel)).Count);
    }

    [Fact]
    public async Task AnAlbumIsToldByItsMeasuredFormatAndSongCountAndItsFilesAreNamedUnderTheirRoot()
    {
        await using var library = await LibraryWithAnMp3AndACdAlbumAsync(postgres);
        var held = library.Get<ILibraryHeldQuality>();
        var kin = (await held.FindAsync(await held.GetAlbumIdsBelowHiResAsync(MusicScope.Everything, Cancel), MusicScope.Everything, Cancel))
            .Single(album => album.Title == "Kin");

        Assert.Equal((QualityClass.Lossy, 2, "Larkin Poe"), (kin.Quality, kin.SongCount, kin.Artist));
        Assert.StartsWith("MP3", kin.Format, StringComparison.Ordinal);
        var songs = await held.GetSongsAsync(kin.AlbumId, MusicScope.Everything, Cancel);
        Assert.Equal([(1, "Larkin/Kin/01.mp3"), (1, "Larkin/Kin/02.mp3")], songs.Select(song => (song.RootId, song.Path)));
        Assert.Empty(await held.GetSongsAsync(kin.AlbumId, new MusicScope([2]), Cancel));
    }

    [Fact]
    public async Task TheAlbumOfAFolderIsFoundWithinItsRootAndScope()
    {
        await using var library = await LibraryWithAnMp3AndACdAlbumAsync(postgres);
        var held = library.Get<ILibraryHeldQuality>();
        var albums = library.Get<ILibraryAlbums>();
        var kin = (await albums.GetListAsync(new AlbumListQuery(MusicScope.Everything) { Text = "Kin" }, Cancel)).Items.Single(entry => entry.Name == "Kin");

        Assert.Equal(kin.Id, await held.FindAlbumIdInFolderAsync(1, "Larkin/Kin", MusicScope.Everything, Cancel));
        Assert.Null(await held.FindAlbumIdInFolderAsync(2, "Larkin/Kin", MusicScope.Everything, Cancel));
        Assert.Null(await held.FindAlbumIdInFolderAsync(1, "Larkin/Kin", new MusicScope([2]), Cancel));
    }
}
