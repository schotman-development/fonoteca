using Fonoteca.Library.Browsing;
using Fonoteca.Library.Lists;
using Fonoteca.Library.Playlists;

namespace Fonoteca.Library.Tests;

public sealed class PlaylistTests(Postgres postgres)
{
    private static readonly MusicScope Everything = MusicScope.Everything;

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static string FileOf(TestLibrary library, string id) =>
        Path.Combine(library.Root(1), "Playlists", id["pl-".Length..] + ".m3u8");

    private static Task<PlaylistRecord?> SetKeysAsync(ILibraryPlaylists playlists, string id, params string[] keys) =>
        playlists.ChangeAsync(id, Everything, _ => Task.FromResult(new PlaylistChange { Keys = keys }), Cancel);

    private static async Task<(TestLibrary Library, ILibraryPlaylists Playlists, IReadOnlyList<Song> Songs)> StartAsync(Postgres postgres)
    {
        var library = await TestLibrary.CreateAsync(postgres);
        library.Add(1, "Ann/One/01.flac", 200, "title=Alpha", "artist=Ann", "album=One", "album_artist=Ann", "track=1", "genre=Jazz", "date=1999");
        library.Add(1, "Ann/One/02.flac", 300, "title=Beta", "artist=Ann", "album=One", "album_artist=Ann", "track=2", "genre=Pop", "date=2001");
        library.Add(1, "Bo/Two/01.flac", 400, "title=Gamma", "artist=Bo", "album=Two", "album_artist=Bo", "track=1", "genre=Jazz", "date=2010");
        await library.ScanAsync();
        var songs = (await library.Get<ILibraryLists>().GetRandomSongsAsync(new RandomSongQuery(10, Everything), Cancel)).OrderBy(song => song.Title).ToList();
        return (library, library.Get<ILibraryPlaylists>(), songs);
    }

    [Fact]
    public async Task APlaylistIsAFileThatListsEditsReordersRenamesAndGoesToTheTrash()
    {
        var (library, playlists, songs) = await StartAsync(postgres);
        await using var _ = library;

        var created = await playlists.CreateAsync("Mix", null, false, Cancel);
        Assert.Equal("Playlists/Mix.m3u8", created.Summary.Path);
        Assert.True(File.Exists(FileOf(library, created.Summary.Id)));

        var filled = await SetKeysAsync(playlists, created.Summary.Id, songs[2].Id, songs[0].Id, songs[1].Id);
        Assert.Equal(["Gamma", "Alpha", "Beta"], filled!.Lines.Select(line => line.Title));
        var text = await File.ReadAllTextAsync(FileOf(library, created.Summary.Id), Cancel);
        Assert.Contains("../Bo/Two/01.flac", text, StringComparison.Ordinal);
        Assert.Contains("#FONOTECA-SONG:" + songs[0].Id, text, StringComparison.Ordinal);

        var reordered = await SetKeysAsync(playlists, created.Summary.Id, songs[0].Id, songs[2].Id);
        Assert.Equal(["Alpha", "Gamma"], reordered!.Lines.Select(line => line.Title));
        Assert.Equal(2, reordered.Summary.SongCount);

        var renamed = await playlists.ChangeAsync(created.Summary.Id, Everything, _ => Task.FromResult(new PlaylistChange { Name = "Better mix" }), Cancel);
        Assert.Equal("pl-Better mix", renamed!.Summary.Id);
        Assert.False(File.Exists(FileOf(library, created.Summary.Id)));
        Assert.Equal(["Alpha", "Gamma"], renamed.Lines.Select(line => line.Title));

        Assert.True(await playlists.DeleteAsync(renamed.Summary.Id, Cancel));
        Assert.False(File.Exists(FileOf(library, renamed.Summary.Id)));
        Assert.Single(Directory.GetFiles(library.Trash, "*.m3u8", SearchOption.AllDirectories));
        Assert.False(await playlists.DeleteAsync(renamed.Summary.Id, Cancel));
        Assert.Null(await playlists.FindAsync("pl-../x", Everything, Cancel));
    }

    [Fact]
    public async Task AFileAnotherProgramWroteIsBelievedAndALineWhoseSongIsGoneKeepsItsText()
    {
        var (library, playlists, songs) = await StartAsync(postgres);
        await using var _ = library;
        Directory.CreateDirectory(Path.Combine(library.Root(1), "Playlists"));
        await File.WriteAllTextAsync(
            Path.Combine(library.Root(1), "Playlists", "Foreign.m3u"),
            "#EXTM3U\n#EXTINF:1,Ann - Alpha\n../Ann/One/01.flac\n#EXTINF:215,Jackie - Vocalise\n../Awakening/10 - Vocalise.mp3\n",
            Cancel);

        var record = Assert.Single(await playlists.GetAllAsync(Everything, Cancel));

        Assert.Equal((1, 1, "Foreign"), (record.Summary.SongCount, record.Summary.MissingCount, record.Summary.Name));
        var missing = record.Lines[1];
        Assert.Null(missing.Song);
        Assert.Equal(("Vocalise", "Jackie", 215), (missing.Title, missing.Artist, missing.Seconds));
        Assert.Equal("missing:../Awakening/10 - Vocalise.mp3", missing.Key);

        var edited = await SetKeysAsync(playlists, record.Summary.Id, missing.Key, songs[0].Id);
        Assert.Equal(["Vocalise", "Alpha"], edited!.Lines.Select(line => line.Title));
        Assert.Contains("../Awakening/10 - Vocalise.mp3", await File.ReadAllTextAsync(Path.Combine(library.Root(1), "Playlists", "Foreign.m3u"), Cancel), StringComparison.Ordinal);
    }

    [Fact]
    public async Task NothingIsWrittenWhileWritesAreOffOrTheRootLooksUnmounted()
    {
        var (library, playlists, _) = await StartAsync(postgres);
        await using var _ = library;
        var created = await playlists.CreateAsync("Mix", null, false, Cancel);

        library.FileWritesAllowed = false;
        var off = await Assert.ThrowsAsync<PlaylistRefusedException>(() => playlists.CreateAsync("Other", null, false, Cancel));
        Assert.Equal(PlaylistRefusal.WritesOff, off.Refusal);
        await Assert.ThrowsAsync<PlaylistRefusedException>(() => playlists.DeleteAsync(created.Summary.Id, Cancel));
        Assert.Single(await playlists.GetAllAsync(Everything, Cancel));

        library.FileWritesAllowed = true;
        foreach (var entry in Directory.GetFileSystemEntries(library.Root(1)).Where(entry => Path.GetFileName(entry) != "Playlists"))
        {
            Directory.Delete(entry, true);
        }

        var unmounted = await Assert.ThrowsAsync<PlaylistRefusedException>(() => playlists.CreateAsync("Other", null, false, Cancel));
        Assert.Equal(PlaylistRefusal.NotMounted, unmounted.Refusal);
        Assert.True(File.Exists(FileOf(library, created.Summary.Id)));
    }

    [Fact]
    public async Task AFileThatIsNotUtf8IsReadAndNeverWritten()
    {
        var (library, playlists, songs) = await StartAsync(postgres);
        await using var _ = library;
        Directory.CreateDirectory(Path.Combine(library.Root(1), "Playlists"));
        var path = Path.Combine(library.Root(1), "Playlists", "Old.m3u");
        byte[] latin1 = [.. "#EXTM3U\n#EXTINF:1,Caf"u8, 0xE9, .. "\n../Ann/One/01.flac\n"u8];
        await File.WriteAllBytesAsync(path, latin1, Cancel);

        var record = Assert.Single(await playlists.GetAllAsync(Everything, Cancel));
        Assert.False(record.IsWritable);

        var refused = await Assert.ThrowsAsync<PlaylistRefusedException>(() => SetKeysAsync(playlists, record.Summary.Id, songs[1].Id));
        Assert.Equal(PlaylistRefusal.NotWritable, refused.Refusal);
        Assert.Equal(latin1, await File.ReadAllBytesAsync(path, Cancel));
    }

    [Fact]
    public async Task AccountsSeeAPrivatePlaylistOnlyAsItsOwnerAndAnOwnerlessOneIsEverybodys()
    {
        var (library, playlists, _) = await StartAsync(postgres);
        await using var _ = library;
        var mine = (await playlists.CreateAsync("Mine", "ann", true, Cancel)).Summary;
        var shared = (await playlists.CreateAsync("Shared", null, false, Cancel)).Summary;

        Assert.True(mine.IsVisibleTo("ann"));
        Assert.False(mine.IsVisibleTo("bo"));
        Assert.False(mine.IsChangeableBy("bo"));
        Assert.True(shared.IsVisibleTo("bo") && shared.IsChangeableBy("bo"));
    }

    [Fact]
    public async Task TheListShowsAtMostFourDifferentAlbumCoversAndCountsWhatIsHeld()
    {
        await using var library = await TestLibrary.CreateAsync(postgres);
        for (var album = 1; album <= 6; album++)
        {
            library.Add(1, $"A/Album{album}/01.flac", 100 + album * 10, $"title=Song {album}", "artist=A", $"album=Album{album}", "album_artist=A", "track=1");
            library.Add(1, $"A/Album{album}/02.flac", 105 + album * 10, $"title=Other {album}", "artist=A", $"album=Album{album}", "album_artist=A", "track=2");
            library.AddImage(1, $"A/Album{album}/cover.jpg");
        }

        await library.ScanAsync();
        var songs = await library.Get<ILibraryLists>().GetRandomSongsAsync(new RandomSongQuery(50, Everything), Cancel);
        var playlists = library.Get<ILibraryPlaylists>();
        var made = await playlists.CreateAsync("Big", null, false, Cancel);
        await SetKeysAsync(playlists, made.Summary.Id, [.. songs.OrderBy(song => song.Title).Select(song => song.Id)]);

        var summary = Assert.Single(await playlists.GetAllAsync(Everything, Cancel)).Summary;

        Assert.Equal((12, 0), (summary.SongCount, summary.MissingCount));
        Assert.Equal(4, summary.CoverIds.Count);
        Assert.Equal(4, summary.CoverIds.Distinct().Count());
        Assert.True(summary.Duration > TimeSpan.FromSeconds(11));
    }

    [Fact]
    public async Task ALineFollowsItsSongWhenTheFileMovesAndKeepsItsTextWhenTheSongIsGone()
    {
        var (library, playlists, songs) = await StartAsync(postgres);
        await using var _ = library;
        var made = await playlists.CreateAsync("Mix", null, false, Cancel);
        await SetKeysAsync(playlists, made.Summary.Id, songs[0].Id, songs[2].Id);

        Directory.Move(Path.Combine(library.Root(1), "Ann"), Path.Combine(library.Root(1), "Ann Moved"));
        File.Delete(Path.Combine(library.Root(1), "Bo/Two/01.flac"));
        await library.ScanAsync();

        var text = await File.ReadAllTextAsync(FileOf(library, made.Summary.Id), Cancel);
        Assert.Contains("../Ann Moved/One/01.flac", text, StringComparison.Ordinal);
        Assert.Contains("../Bo/Two/01.flac", text, StringComparison.Ordinal);
        var record = (await playlists.FindAsync(made.Summary.Id, Everything, Cancel))!;
        Assert.Equal((1, 1), (record.Summary.SongCount, record.Summary.MissingCount));
        Assert.Equal("Gamma", record.Lines[1].Title);
    }

    [Fact]
    public async Task ALineIsLeftAloneWhenTheScanSawNothingOrWritesAreOff()
    {
        var (library, playlists, songs) = await StartAsync(postgres);
        await using var _ = library;
        var made = await playlists.CreateAsync("Mix", null, false, Cancel);
        await SetKeysAsync(playlists, made.Summary.Id, songs[0].Id);
        var before = await File.ReadAllTextAsync(FileOf(library, made.Summary.Id), Cancel);

        library.FileWritesAllowed = false;
        Directory.Move(Path.Combine(library.Root(1), "Ann"), Path.Combine(library.Root(1), "Ann Moved"));
        await library.ScanAsync();

        Assert.Equal(before, await File.ReadAllTextAsync(FileOf(library, made.Summary.Id), Cancel));
    }

    private static SmartRules Rules(string order = SmartOrders.Title, int? limit = null, params SmartCondition[] conditions) =>
        new(new SmartGroup(SmartMatch.All, conditions, []), order, limit, 7);

    [Fact]
    public async Task SmartRulesChooseSongsByFieldOperatorOrderAndLimitAndPreviewNeedsNoSave()
    {
        var (library, playlists, _) = await StartAsync(postgres);
        await using var _ = library;

        async Task<string[]> TitlesAsync(SmartRules rules) =>
            [.. (await playlists.PreviewAsync(rules, Everything, Cancel)).Songs.Select(song => song.Title)];

        Assert.Equal(["Alpha", "Gamma"], await TitlesAsync(Rules(conditions: new SmartCondition("genre", "isAnyOf", ["jazz"]))));
        Assert.Equal(["Beta"], await TitlesAsync(Rules(conditions: new SmartCondition("genre", "isNoneOf", ["Jazz"]))));
        Assert.Equal(["Beta", "Gamma"], await TitlesAsync(Rules(SmartOrders.Year, conditions: new SmartCondition("year", "atLeast", ["2000"]))));
        Assert.Equal(["Beta"], await TitlesAsync(Rules(conditions: [new SmartCondition("album", "is", ["one"]), new SmartCondition("title", "contains", ["et"])])));
        Assert.Equal(["Gamma"], await TitlesAsync(Rules(conditions: new SmartCondition("album", "doesNotContain", ["one"]))));
        Assert.Equal(["Alpha", "Beta"], await TitlesAsync(Rules(conditions: new SmartCondition("artistName", "is", ["Ann"]))));
        Assert.Equal(["Alpha", "Beta", "Gamma"], await TitlesAsync(Rules(conditions: new SmartCondition("format", "isAnyOf", ["FLAC"]))));
        Assert.Equal(["Alpha", "Beta"], await TitlesAsync(Rules(conditions: new SmartCondition("path", "contains", ["ann/one"]))));
        Assert.Equal(["Alpha", "Beta", "Gamma"], await TitlesAsync(Rules(conditions: new SmartCondition("added", "inTheLast", ["1"]))));
        Assert.Equal(["Gamma"], await TitlesAsync(Rules(SmartOrders.Album, 1, new SmartCondition("year", "atLeast", ["2005"]))));
        Assert.Equal(2, (await TitlesAsync(Rules(SmartOrders.Newest, 2))).Length);
        Assert.Empty(Directory.GetFiles(library.Root(1), "*.m3u8", SearchOption.AllDirectories));

        var any = new SmartRules(new SmartGroup(SmartMatch.Any, [new("title", "is", ["alpha"])], [new SmartGroup(SmartMatch.All, [new("genre", "isAnyOf", ["Pop"]), new("year", "is", ["2001"])], [])]), SmartOrders.Title, null, 1);
        Assert.Equal(["Alpha", "Beta"], await TitlesAsync(any));

        var random = Rules(SmartOrders.Random);
        Assert.Equal(await TitlesAsync(random), await TitlesAsync(random));
        await Assert.ThrowsAsync<PlaylistRefusedException>(() => playlists.PreviewAsync(Rules(conditions: new SmartCondition("mood", "is", ["x"])), Everything, Cancel));
    }

    [Fact]
    public async Task ASongIsInASmartPlaylistOnceAsItsBestCopyAndWhatTheScopeCannotSeeIsLeftOut()
    {
        await using var library = await TestLibrary.CreateAsync(postgres, roots: 2);
        var first = library.Add(1, "Ann/One/01.flac", 200, "title=Alpha", "artist=Ann");
        File.Copy(first, Path.Combine(library.Root(2), "copy.flac"));
        library.Add(2, "Only/02.flac", 300, "title=Beta", "artist=Bo");
        await library.ScanAsync();
        var playlists = library.Get<ILibraryPlaylists>();

        var all = await playlists.PreviewAsync(Rules(), Everything, Cancel);
        var firstRoot = await playlists.PreviewAsync(Rules(), new MusicScope([1]), Cancel);

        Assert.Equal(["Alpha", "Beta"], all.Songs.Select(song => song.Title));
        Assert.Equal(["Alpha"], firstRoot.Songs.Select(song => song.Title));
    }

    [Fact]
    public async Task SavingRulesWritesTheFileWholeAndEveryScanWritesItAgainButOnlyWhenItChanged()
    {
        var (library, playlists, _) = await StartAsync(postgres);
        await using var _ = library;

        var created = await playlists.CreateSmartAsync("Jazz", Rules(conditions: new SmartCondition("genre", "isAnyOf", ["Jazz"])), null, Everything, Cancel);
        Assert.True(created.Written);
        var id = created.Playlist!.Summary.Id;
        var path = FileOf(library, id);
        Assert.Equal(["Alpha", "Gamma"], created.Playlist.Lines.Select(line => line.Title));
        Assert.Contains("#FONOTECA-SMART:", await File.ReadAllTextAsync(path, Cancel), StringComparison.Ordinal);
        Assert.True(created.Playlist.Summary.IsSmart);

        var written = File.GetLastWriteTimeUtc(path);
        await Task.Delay(1100, Cancel);
        await library.ScanAsync();
        Assert.Equal(written, File.GetLastWriteTimeUtc(path));

        library.Add(1, "Cy/Three/01.flac", 500, "title=Delta", "artist=Cy", "genre=Jazz");
        await library.ScanAsync();
        Assert.Contains("Delta", await File.ReadAllTextAsync(path, Cancel), StringComparison.Ordinal);
        Assert.Equal(["Alpha", "Delta", "Gamma"], (await playlists.FindAsync(id, Everything, Cancel))!.Lines.Select(line => line.Title));

        var refused = await Assert.ThrowsAsync<PlaylistRefusedException>(() => SetKeysAsync(playlists, id, "x"));
        Assert.Equal(PlaylistRefusal.SmartPlaylist, refused.Refusal);
    }

    [Fact]
    public async Task SavingSmartRulesWithWritesOffIsADryRun()
    {
        var (library, playlists, _) = await StartAsync(postgres);
        await using var _ = library;
        var created = await playlists.CreateSmartAsync("Jazz", Rules(conditions: new SmartCondition("genre", "isAnyOf", ["Jazz"])), null, Everything, Cancel);
        var path = FileOf(library, created.Playlist!.Summary.Id);
        var before = await File.ReadAllTextAsync(path, Cancel);

        library.FileWritesAllowed = false;
        var dry = await playlists.SaveRulesAsync(created.Playlist.Summary.Id, Rules(conditions: new SmartCondition("genre", "isAnyOf", ["Pop"])), Everything, Cancel);
        var dryNew = await playlists.CreateSmartAsync("New", Rules(), null, Everything, Cancel);

        Assert.False(dry!.Written);
        Assert.Equal(["Beta"], dry.Preview.Songs.Select(song => song.Title));
        Assert.False(dryNew.Written);
        Assert.Null(dryNew.Playlist);
        Assert.Equal(before, await File.ReadAllTextAsync(path, Cancel));
        Assert.Null(await playlists.SaveRulesAsync("pl-nothing", Rules(), Everything, Cancel));
    }

    [Fact]
    public async Task TheFieldCatalogueOffersTheFormatsAndGenresTheLibraryHolds()
    {
        var (library, playlists, _) = await StartAsync(postgres);
        await using var _ = library;

        var fields = await playlists.GetSmartFieldsAsync(Everything, Cancel);

        Assert.Equal(["flac"], fields.Single(field => field.Id == "format").Choices);
        Assert.Equal(["Jazz", "Pop"], fields.Single(field => field.Id == "genre").Choices);
        Assert.Equal(SmartFields.All.Count, fields.Count);
    }
}
