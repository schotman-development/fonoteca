using Fonoteca.Library.Browsing;
using Fonoteca.Library.Catalogue;
using Fonoteca.Library.Quality;

namespace Fonoteca.Library.Tests;

public sealed class CatalogueTests(Postgres postgres)
{
    private const string Release = "11111111-2222-3333-4444-5555555555ab";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static async Task<TestLibrary> LibraryWithFiveAlbumsAsync(Postgres postgres)
    {
        var library = await TestLibrary.CreateAsync(postgres, roots: 2);
        library.Add(1, "Miles/Kind of Blue/01.flac", 200, "title=So What", "album=Kind of Blue", "artist=Miles Davis",
            "album_artist=Miles Davis", "genre=Jazz", "label=Columbia", $"musicbrainz_albumid={Release}", "date=1959");
        library.Add(1, "Miles/Kind of Blue/02.flac", 210, "title=Blue in Green", "album=Kind of Blue", "artist=Bill Evans Trio",
            "album_artist=Miles Davis", "genre=Jazz", "label=Columbia", $"musicbrainz_albumid={Release}", "date=1959");
        library.AddImage(1, "Miles/Kind of Blue/cover.jpg");
        library.Add(1, "Larkin/Kin/01.mp3", 300, "title=Kin", "album=Kin", "artist=Larkin Poe", "album_artist=Larkin Poe", "genre=Blues", "date=2014");
        library.Add(1, "Dup1/Same/01.flac", 400, "title=One", "album=Same", "artist=Dup", "album_artist=Dup");
        library.Add(1, "Dup2/Same/01.flac", 410, "title=One", "album=Same", "artist=Dup", "album_artist=Dup");
        library.Add(1, "Downloads/Blues Summit/01.flac", 500, "title=Loose");
        library.Add(2, "Other/Hidden/01.flac", 600, "title=Hidden", "album=Hidden", "artist=Other", "album_artist=Other");
        await library.ScanAsync();
        return library;
    }

    private static string[] Names(Page<AlbumListEntry> page) => [.. page.Items.Select(entry => entry.Name).Order()];

    [Fact]
    public async Task AlbumsAndFoldersOfUntaggedSongsAreListedWithTheirFormatAndWhatIsWrongWithThem()
    {
        await using var library = await LibraryWithFiveAlbumsAsync(postgres);
        var albums = library.Get<ILibraryAlbums>();

        var page = await albums.GetListAsync(new AlbumListQuery(new MusicScope([1])) { Sort = AlbumSort.Name }, Cancel);

        Assert.Equal(5, page.Total);
        Assert.Equal(["Downloads/Blues Summit", "Kin", "Kind of Blue", "Same", "Same"], page.Items.Select(entry => entry.Name));
        var kind = page.Items.Single(entry => entry.Name == "Kind of Blue");
        Assert.StartsWith("FLAC", kind.Format, StringComparison.Ordinal);
        Assert.Equal(QualityClass.CdQuality, kind.Quality);
        Assert.Equal(2, kind.SongCount);
        Assert.Equal(1959, kind.Year);
        Assert.Equal(Release, kind.MusicBrainzId);
        Assert.True(kind.HasCover);
        Assert.Empty(kind.Statuses);
        var kin = page.Items.Single(entry => entry.Name == "Kin");
        Assert.StartsWith("MP3", kin.Format, StringComparison.Ordinal);
        Assert.Equal([AlbumStatus.Upgrade], kin.Statuses);
        Assert.All(page.Items.Where(entry => entry.Name == "Same"), entry => Assert.Equal([AlbumStatus.Duplicate], entry.Statuses));
        var folder = page.Items.Single(entry => entry.IsFolder);
        Assert.Equal([AlbumStatus.Unidentified], folder.Statuses);
        Assert.Equal(1, folder.SongCount);
        Assert.StartsWith("FLAC", folder.Format, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(AlbumStatus.Upgrade, new[] { "Kin" })]
    [InlineData(AlbumStatus.Duplicate, new[] { "Same", "Same" })]
    [InlineData(AlbumStatus.Unidentified, new[] { "Downloads/Blues Summit" })]
    public async Task AStatusFilterKeepsOnlyWhatHasThatStatus(AlbumStatus status, string[] expected)
    {
        await using var library = await LibraryWithFiveAlbumsAsync(postgres);

        var page = await library.Get<ILibraryAlbums>().GetListAsync(new AlbumListQuery(MusicScope.Everything) { Status = status }, Cancel);

        Assert.Equal(expected, Names(page));
        Assert.Equal(expected.Length, page.Total);
    }

    [Theory]
    [InlineData(AlbumHealth.NoMusicBrainz, new[] { "Hidden", "Kin", "Same", "Same" })]
    [InlineData(AlbumHealth.Incomplete, new[] { "Hidden", "Kin", "Same", "Same" })]
    [InlineData(AlbumHealth.NoCover, new[] { "Hidden", "Kin", "Same", "Same" })]
    public async Task AHealthFilterListsAlbumsThatLackTheTagAndNeverAFolder(AlbumHealth health, string[] expected)
    {
        await using var library = await LibraryWithFiveAlbumsAsync(postgres);

        var page = await library.Get<ILibraryAlbums>().GetListAsync(new AlbumListQuery(MusicScope.Everything) { Health = health }, Cancel);

        Assert.Equal(expected, Names(page));
    }

    [Fact]
    public async Task AnAlbumWithAGenreButNoLabelIsIncompleteAndOneWithBothIsNot()
    {
        await using var library = await LibraryWithFiveAlbumsAsync(postgres);

        var incomplete = await library.Get<ILibraryAlbums>().GetListAsync(new AlbumListQuery(MusicScope.Everything) { Health = AlbumHealth.Incomplete }, Cancel);

        Assert.DoesNotContain(incomplete.Items, entry => entry.Name == "Kind of Blue");
        Assert.Contains(incomplete.Items, entry => entry.Name == "Kin");
    }

    [Fact]
    public async Task AScopeListsNothingOutsideItsRootsAndAPageIsCutAfterTheTotalIsCounted()
    {
        await using var library = await LibraryWithFiveAlbumsAsync(postgres);
        var albums = library.Get<ILibraryAlbums>();

        var second = await albums.GetListAsync(new AlbumListQuery(MusicScope.Everything) { Sort = AlbumSort.Name, Offset = 4, Count = 5 }, Cancel);
        var inRootTwo = await albums.GetListAsync(new AlbumListQuery(new MusicScope([2])), Cancel);
        var none = await albums.GetListAsync(new AlbumListQuery(new MusicScope([])), Cancel);

        Assert.Equal(2, second.Items.Count);
        Assert.Equal(6, second.Total);
        Assert.Equal(["Hidden"], inRootTwo.Items.Select(entry => entry.Name));
        Assert.Equal(0, none.Total);
        Assert.Null(await albums.FindAsync((await albums.GetListAsync(new AlbumListQuery(MusicScope.Everything) { Status = AlbumStatus.Upgrade }, Cancel)).Items[0].Id, new MusicScope([2]), Cancel));
    }

    [Fact]
    public async Task ATextNarrowsTheListAndEachSortOrdersIt()
    {
        await using var library = await LibraryWithFiveAlbumsAsync(postgres);
        var albums = library.Get<ILibraryAlbums>();

        var matching = await albums.GetListAsync(new AlbumListQuery(MusicScope.Everything) { Text = "kind blue" }, Cancel);
        var byYear = await albums.GetListAsync(new AlbumListQuery(MusicScope.Everything) { Sort = AlbumSort.Year, Health = AlbumHealth.Incomplete }, Cancel);
        var byArtist = await albums.GetListAsync(new AlbumListQuery(MusicScope.Everything) { Sort = AlbumSort.Artist }, Cancel);

        Assert.Equal(["Kind of Blue"], matching.Items.Select(entry => entry.Name));
        Assert.Equal("Kin", byYear.Items[0].Name);
        Assert.Equal(["Downloads/Blues Summit", "Same", "Same", "Kin", "Kind of Blue", "Hidden"], byArtist.Items.Select(entry => entry.Name));
    }

    [Fact]
    public async Task AnAlbumOpensWithItsTracksThePerformerWhereItDiffersAndItsTags()
    {
        await using var library = await LibraryWithFiveAlbumsAsync(postgres);
        var albums = library.Get<ILibraryAlbums>();
        var id = (await albums.GetListAsync(new AlbumListQuery(MusicScope.Everything) { Text = "kind of blue" }, Cancel)).Items.Single().Id;

        var record = (await albums.FindAsync(id, MusicScope.Everything, Cancel))!;

        Assert.Equal(["So What", "Blue in Green"], record.Tracks.Select(track => track.Title).Order(StringComparer.Ordinal).Reverse());
        Assert.Null(record.Tracks.Single(track => track.Title == "So What").Performer);
        Assert.Equal("Bill Evans Trio", record.Tracks.Single(track => track.Title == "Blue in Green").Performer);
        Assert.Equal("02.flac", record.Tracks.Single(track => track.Title == "Blue in Green").FileName);
        Assert.Equal("Kind of Blue", record.Tags.Title);
        Assert.Equal(["Columbia"], record.Tags.Labels);
        Assert.Equal(["Jazz"], record.Tags.Genres);
        Assert.Equal("Miles/Kind of Blue", record.Tags.Folder);
        Assert.Equal(Release, record.Tags.MusicBrainzReleaseId);
        Assert.Equal(new PartialDate(1959), record.Tags.Released);
        Assert.Null(await albums.FindAsync("al-nothing", MusicScope.Everything, Cancel));
        Assert.Null(await albums.FindAsync((await albums.GetListAsync(new AlbumListQuery(MusicScope.Everything) { Status = AlbumStatus.Unidentified }, Cancel)).Items.Single().Id, MusicScope.Everything, Cancel));
    }

    [Fact]
    public async Task SongsAreListedOnceEachInTheOrderAskedWithTheirFormat()
    {
        await using var library = await LibraryWithFiveAlbumsAsync(postgres);
        var songs = library.Get<ILibrarySongs>();

        var byTitle = await songs.GetListAsync(new SongListQuery(new MusicScope([1])) { Sort = SongSort.Title }, Cancel);
        var matching = await songs.GetListAsync(new SongListQuery(MusicScope.Everything) { Text = "evans" }, Cancel);
        var paged = await songs.GetListAsync(new SongListQuery(MusicScope.Everything) { Sort = SongSort.Title, Offset = 1, Count = 2 }, Cancel);

        Assert.Equal(6, byTitle.Total);
        Assert.Equal("Blue in Green", byTitle.Items[0].Title);
        Assert.Equal("Blue in Green", matching.Items.Single().Title);
        Assert.StartsWith("FLAC", matching.Items.Single().Format, StringComparison.Ordinal);
        Assert.Equal(2, paged.Items.Count);
        Assert.Equal(7, paged.Total);
    }

    [Fact]
    public async Task AFolderListsItsFoldersSongsAndTheFilesBesideThemWithTheirKindAndTheCataloguesLabel()
    {
        await using var library = await LibraryWithFiveAlbumsAsync(postgres);
        File.WriteAllText(Path.Combine(library.Root(1), "Miles/Kind of Blue/booklet-01.jpg"), "x");
        File.WriteAllText(Path.Combine(library.Root(1), "Miles/Kind of Blue/album.cue"), "x");
        File.WriteAllText(Path.Combine(library.Root(1), "Miles/Kind of Blue/.hidden"), "x");
        var files = library.Get<ILibraryFiles>();
        var roots = (await files.FindFolderAsync(null, MusicScope.Everything, Cancel))!;
        var miles = roots.Entries.Single(entry => entry.Name == "Miles");
        var artistFolder = (await files.FindFolderAsync(miles.Id, MusicScope.Everything, Cancel))!;
        var albumEntry = artistFolder.Entries.Single();

        var album = (await files.FindFolderAsync(albumEntry.Id, MusicScope.Everything, Cancel))!;

        Assert.Equal(["Downloads", "Dup1", "Dup2", "Larkin", "Miles", "Other"], roots.Entries.Select(entry => entry.Name));
        Assert.Equal(FileEntryKind.Folder, albumEntry.Kind);
        Assert.NotNull(albumEntry.AlbumId);
        Assert.Equal("Kind of Blue", album.Name);
        Assert.Equal("Miles/Kind of Blue", album.Path);
        Assert.Equal([new FolderCrumb(miles.Id!, "Miles")], album.Crumbs);
        Assert.True(album.IsOnDisk);
        Assert.Equal(
            ["01.flac", "02.flac", "album.cue", "booklet-01.jpg", "cover.jpg"],
            album.Entries.Select(entry => entry.Name));
        Assert.Equal(
            [FileEntryKind.Audio, FileEntryKind.Audio, FileEntryKind.Other, FileEntryKind.Booklet, FileEntryKind.Cover],
            album.Entries.Select(entry => entry.Kind));
        Assert.Equal("Recording · So What", album.Entries[0].Catalogue);
        Assert.Equal("Recording · Bill Evans Trio", album.Entries[1].Catalogue);
        Assert.Equal("Booklet", album.Entries[3].Catalogue);
        Assert.Equal("Cover", album.Entries[4].Catalogue);
        Assert.NotNull(album.Entries[0].Id);
        Assert.Null(album.Entries[4].Id);
        Assert.All(album.Entries, entry => Assert.NotNull(entry.Modified));
        Assert.All(album.Entries, entry => Assert.True(entry.Size > 0));
    }

    [Fact]
    public async Task AFolderOutsideTheScopeIsNotFoundAndAFolderGoneFromDiskIsListedFromTheIndexAlone()
    {
        await using var library = await LibraryWithFiveAlbumsAsync(postgres);
        var files = library.Get<ILibraryFiles>();
        var hidden = (await files.FindFolderAsync(null, MusicScope.Everything, Cancel))!.Entries.Single(entry => entry.Name == "Other");

        Assert.Null(await files.FindFolderAsync(hidden.Id, new MusicScope([1]), Cancel));
        var inside = (await files.FindFolderAsync(hidden.Id, new MusicScope([2]), Cancel))!;
        Assert.Equal("Hidden", inside.Entries.Single().Name);
        Directory.Delete(Path.Combine(library.Root(2), "Other", "Hidden"), recursive: true);
        var album = (await files.FindFolderAsync(inside.Entries.Single().Id, new MusicScope([2]), Cancel))!;

        Assert.False(album.IsOnDisk);
        Assert.Equal(["01.flac"], album.Entries.Select(entry => entry.Name));
    }

    [Fact]
    public async Task AFileIsOpenedByItsSongIdWithinTheScopeOnly()
    {
        await using var library = await LibraryWithFiveAlbumsAsync(postgres);
        var songs = library.Get<ILibrarySongs>();
        var hidden = (await songs.GetListAsync(new SongListQuery(MusicScope.Everything) { Text = "hidden" }, Cancel)).Items.Single();
        var files = library.Get<ILibraryFiles>();

        var record = (await files.FindFileAsync(hidden.Id, new MusicScope([2]), Cancel))!;

        Assert.Equal("Hidden", record.Title);
        Assert.Equal("01.flac", record.FileName);
        Assert.StartsWith("FLAC", record.Format, StringComparison.Ordinal);
        Assert.Null(await files.FindFileAsync(hidden.Id, new MusicScope([1]), Cancel));
    }

    [Fact]
    public async Task AnAlbumOfDifferentFilesIsToldByHowManyHoldEachFormatAndIsAsGoodAsItsWorstFile()
    {
        await using var library = await TestLibrary.CreateAsync(postgres);
        library.Add(1, "Band/Mixed/01.flac", 200, "title=One", "album=Mixed", "artist=Band", "album_artist=Band");
        library.Add(1, "Band/Mixed/02.flac", 210, "title=Two", "album=Mixed", "artist=Band", "album_artist=Band");
        library.Add(1, "Band/Mixed/03.mp3", 220, "title=Bonus", "album=Mixed", "artist=Band", "album_artist=Band");
        await library.ScanAsync();

        var entry = (await library.Get<ILibraryAlbums>().GetListAsync(new AlbumListQuery(MusicScope.Everything), Cancel)).Items.Single();

        Assert.StartsWith("FLAC", entry.Format, StringComparison.Ordinal);
        Assert.Contains(" + MP3 ", entry.Format, StringComparison.Ordinal);
        Assert.Equal(QualityClass.Lossy, entry.Quality);
        Assert.Equal([AlbumStatus.Upgrade], entry.Statuses);
    }
}
