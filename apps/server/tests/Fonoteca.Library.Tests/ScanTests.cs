using Fonoteca.Library.Browsing;
using Fonoteca.Library.Index;
using Fonoteca.Library.Lists;
using Fonoteca.Library.Retrieval;
using Fonoteca.Library.Scan;
using Fonoteca.Library.Search;
using Microsoft.EntityFrameworkCore;

[assembly: AssemblyFixture(typeof(Fonoteca.Library.Tests.Postgres))]

namespace Fonoteca.Library.Tests;

public sealed class ScanTests(Postgres postgres)
{
    private static readonly MusicScope Everything = MusicScope.Everything;

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task BrowsesListsSearchesAndServesWhatTheFilesSay()
    {
        await using var library = await TestLibrary.CreateAsync(postgres, roots: 2);
        var first = library.Add(1, "Björk/Debut/CD1/01.flac", 200, "title=Human Behaviour", "album=Debut", "artist=Björk",
            "album_artist=Björk", "track=1", "disc=1", "genre=Pop", "date=1993-07-05", "composer=Nellee Hooper");
        library.Add(1, "Björk/Debut/CD2/01.mp3", 300, "title=Play Dead", "album=Debut", "artist=Björk",
            "album_artist=Björk", "track=1", "disc=2", "genre=pop", "date=1993");
        library.Add(1, "loose.ogg", 400, "title=Loose");
        Directory.CreateDirectory(Path.Combine(library.Root(2), "Mixes"));
        File.Copy(first, Path.Combine(library.Root(2), "Mixes/copy.flac"));
        library.AddImage(1, "Björk/Debut/cover.jpg");
        library.AddImage(1, "Björk/artist.png");
        await File.WriteAllTextAsync(Path.Combine(library.Root(1), "Björk/Debut/CD1/01.lrc"), "[00:00.50]if you ever", Cancel);
        await File.WriteAllTextAsync(Path.Combine(library.Root(1), "broken.mp3"), "not audio", Cancel);

        await library.ScanAsync();

        Assert.Equal(new ScanState(false, 3), await library.Get<ILibraryScan>().GetStateAsync(Everything, Cancel));
        var catalogue = library.Get<ILibraryCatalogue>();
        var artists = await catalogue.GetArtistsAsync(Everything, Cancel);
        var bjork = Assert.Single(artists, artist => artist.Name == "Björk");
        Assert.True(bjork.HasCover);
        Assert.Equal(["albumartist", "artist"], bjork.Roles);

        var details = await catalogue.FindArtistAsync(bjork.Id, Everything, Cancel);
        var debut = Assert.Single(details!.Albums, album => album.Name == "Debut" && album.SongCount == 2);
        Assert.Equal(1993, debut.Year);
        Assert.True(debut.HasCover);
        Assert.NotNull(debut.Folder);

        var album = await catalogue.FindAlbumAsync(debut.Id, Everything, Cancel);
        Assert.Equal(["Human Behaviour", "Play Dead"], album!.Songs.Select(song => song.Title));
        var song = album.Songs[0];
        Assert.Equal("flac", song.Suffix);
        Assert.Equal("Nellee Hooper", song.Composer);
        Assert.True(song.Duration > TimeSpan.FromSeconds(0.9));
        Assert.Equal(song.Id, (await catalogue.FindSongAsync(song.Id, Everything, Cancel))!.Id);
        Assert.Equal(new GenreCount("Pop", 2, 1) with { AlbumCount = 1 }, Assert.Single(await catalogue.GetGenresAsync(new MusicScope([1]), Cancel)) with { Name = "Pop" });

        // The copy in the second root is the same song, and the only one that root has.
        var second = await catalogue.FindSongAsync(song.Id, new MusicScope([2]), Cancel);
        Assert.Equal("Mixes/copy.flac", second!.Path);
        Assert.Null(await catalogue.FindArtistAsync(bjork.Id, new MusicScope([]), Cancel));

        var folders = library.Get<ILibraryFolders>();
        var top = await folders.GetRootContentsAsync(Everything, Cancel);
        Assert.Equal(["Björk", "Mixes"], top.Folders.Select(folder => folder.Name));
        Assert.Equal("Loose", Assert.Single(top.Songs).Title);
        var artistFolder = await folders.FindFolderAsync(top.Folders[0].Id, Everything, Cancel);
        Assert.Equal(debut.Folder.Id, Assert.Single(artistFolder!.Contents.Folders).Id);
        Assert.True(await folders.GetLastChangedAsync(Cancel) > DateTimeOffset.UnixEpoch);

        var lists = library.Get<ILibraryLists>();
        foreach (var selection in new AlbumSelection[]
        {
            new AlbumSelection.AtRandom(), new AlbumSelection.NewestFirst(), new AlbumSelection.ByName(),
            new AlbumSelection.ByArtist(), new AlbumSelection.InYears(2000, 1990), new AlbumSelection.InGenre("POP"),
            new AlbumSelection.Matching("bjork deb"), new AlbumSelection.Among([debut.Folder.Id]),
        })
        {
            var found = await lists.GetAlbumsAsync(new AlbumQuery(selection, new MusicScope([1])) { ForFolderViews = true, Count = 10 }, Cancel);
            Assert.Equal(debut.Id, Assert.Single(found).Id);
        }

        Assert.Equal(3, (await lists.GetRandomSongsAsync(new RandomSongQuery(10, Everything), Cancel)).Count);
        Assert.Equal(2, (await lists.GetRandomSongsAsync(new RandomSongQuery(10, Everything) { Genre = "Pop", FromYear = 1990, ToYear = 2000 }, Cancel)).Count);
        Assert.Equal(2, (await lists.GetSongsByGenreAsync(new GenreSongQuery("Pop", 0, 10, Everything), Cancel)).Count);
        Assert.Equal([song.Id, song.Id], (await lists.FindSongsAsync([song.Id, "so-none", song.Id], Everything, Cancel)).Select(each => each.Id));
        Assert.Single(await lists.FindArtistsAsync([bjork.Id], new MusicScope([2]), Cancel));
        var foundFolders = await lists.FindFoldersAsync([debut.Folder.Id, top.Folders[0].Id], Everything, Cancel);
        Assert.Equal([true, false], foundFolders.Select(found => found.IsAlbum));

        var search = library.Get<ILibrarySearch>();
        Assert.Equal(bjork.Id, Assert.Single(await search.SearchArtistsAsync(new SearchQuery("BJORK", 0, 10, new MusicScope([1])), Cancel)).Id);
        Assert.Equal("Play Dead", Assert.Single(await search.SearchSongsAsync(new SearchQuery("dead bjork", 0, 10, Everything), Cancel)).Title);
        Assert.Equal(3, (await search.SearchSongsAsync(new SearchQuery("", 0, 10, Everything), Cancel)).Count);
        Assert.Equal("Björk", Assert.Single(await search.SearchArtistFoldersAsync(new SearchQuery("bj", 0, 10, Everything), Cancel)).Name);

        // PostgreSQL refuses a NUL, which a client can put in any text.
        Assert.Null(await catalogue.FindSongAsync("so-\0", Everything, Cancel));
        Assert.Null(await catalogue.FindArtistAsync("\0", Everything, Cancel));
        Assert.Null(await catalogue.FindAlbumAsync("\0", Everything, Cancel));
        Assert.Null(await folders.FindFolderAsync("\0", Everything, Cancel));
        Assert.Empty(await lists.FindSongsAsync(["\0"], Everything, Cancel));
        Assert.Empty(await lists.GetAlbumsAsync(new AlbumQuery(new AlbumSelection.InGenre("\0"), Everything), Cancel));
        Assert.Empty(await search.SearchSongsAsync(new SearchQuery("\0", 0, 10, Everything), Cancel));

        var media = library.Get<IMediaFiles>();
        Assert.Null(await media.FindCoverAsync("al-\0", null, Everything, Cancel));
        Assert.Null(await media.FindSongFileAsync("\0", Everything, Cancel));
        var file = await media.FindSongFileAsync(song.Id, Everything, Cancel);
        Assert.Equal(first, file!.FullPath);
        Assert.Equal("flac", file.Codec);
        foreach (var id in new[] { song.Id, debut.Id, debut.Folder.Id, bjork.Id })
        {
            Assert.NotNull(await media.FindCoverAsync(id, null, Everything, Cancel));
        }

        var cover = await media.FindCoverAsync(debut.Id, 16, Everything, Cancel);
        Assert.Equal("image/jpeg", cover!.ContentType);
        Assert.Null(await media.FindCoverAsync(debut.Id, null, new MusicScope([2]), Cancel));
        var lyrics = await media.FindSongLyricsAsync(song.Id, Everything, Cancel);
        Assert.Equal(TimeSpan.FromSeconds(0.5), Assert.Single(Assert.Single(lyrics!).Lines).Start);
        Assert.Equal("if you ever", (await media.FindLyricsAsync("björk", "human behaviour", Everything, Cancel))!.Text);
    }

    [Fact]
    public async Task KeepsASongsIdThroughRetagsAndMovesAndTellsOfAnAlbumsMove()
    {
        await using var library = await TestLibrary.CreateAsync(postgres);
        var file = library.Add(1, "A/Old/01.flac", 500, "title=One", "album=Album", "artist=A");
        await library.ScanAsync();
        var catalogue = library.Get<ILibraryCatalogue>();
        var before = (await Songs(library))[0];

        await library.ScanAsync();
        var unchangedAt = await library.Get<ILibraryFolders>().GetLastChangedAsync(Cancel);
        await library.ScanAsync();
        Assert.Equal(unchangedAt, await library.Get<ILibraryFolders>().GetLastChangedAsync(Cancel));

        TestLibrary.Retag(file, "title=Renamed");
        Directory.Move(Path.Combine(library.Root(1), "A/Old"), Path.Combine(library.Root(1), "A/New"));
        await library.ScanAsync();

        var after = (await Songs(library))[0];
        Assert.Equal(before.Id, after.Id);
        Assert.Equal("Renamed", after.Title);
        Assert.Equal(before.Added, after.Added);
        Assert.NotEqual(before.AlbumId, after.AlbumId);
        Assert.Equal([(before.AlbumId!, after.AlbumId!)], library.Moves);
        Assert.NotNull(await catalogue.FindAlbumAsync(after.AlbumId!, Everything, Cancel));
    }

    [Fact]
    public async Task TellsWhereAnAlbumWentWhenItJoinedAnother()
    {
        await using var library = await TestLibrary.CreateAsync(postgres);
        library.Add(1, "A/One/01.flac", 500, "title=One", "album=Album", "artist=A");
        var second = library.Add(1, "A/Two/02.flac", 600, "title=Two", "album=Other", "artist=A");
        await library.ScanAsync();
        var songs = await Songs(library);
        var joined = songs.Single(song => song.Title == "One").AlbumId!;
        var gone = songs.Single(song => song.Title == "Two").AlbumId!;

        TestLibrary.Retag(second, "album=Album");
        File.Move(second, Path.Combine(library.Root(1), "A/One/02.flac"));
        await library.ScanAsync();

        Assert.Equal([(gone, joined)], library.Moves);
    }

    [Fact]
    public async Task TellsOfNoMoveWhenAnAlbumsSongsWentSeparateWays()
    {
        await using var library = await TestLibrary.CreateAsync(postgres);
        library.Add(1, "A/One/01.flac", 500, "title=One", "album=Album", "artist=A");
        var second = library.Add(1, "A/One/02.flac", 600, "title=Two", "album=Album", "artist=A");
        await library.ScanAsync();

        TestLibrary.Retag(second, "album=Elsewhere");
        File.Move(second, Path.Combine(library.Root(1), "A/Other.flac"));
        await library.ScanAsync();

        Assert.Empty(library.Moves);
    }

    [Fact]
    public async Task KeepsWhatItCannotSeeAndDropsWhatIsGone()
    {
        await using var library = await TestLibrary.CreateAsync(postgres);
        var one = library.Add(1, "A/01.flac", 600, "title=One");
        var two = library.Add(1, "A/02.flac", 700, "title=Two");
        await library.ScanAsync();

        File.Delete(two);
        await library.ScanAsync();
        Assert.Equal("One", Assert.Single(await Songs(library)).Title);

        // An emptied root looks like an unmounted one.
        File.Delete(one);
        await library.ScanAsync();
        Assert.Single(await Songs(library));

        Directory.Delete(library.Root(1), recursive: true);
        await library.ScanAsync();
        Assert.Single(await Songs(library));
        Directory.CreateDirectory(library.Root(1));
    }

    [Fact]
    public async Task ARootEmptiedByAMoveKeepsNothingAndTheAlbumIsFollowed()
    {
        await using var library = await TestLibrary.CreateAsync(postgres, roots: 2);
        library.Add(1, "A/Keeper/01.flac", 800, "title=One", "album=Keeper");
        await library.ScanAsync();
        var before = (await Songs(library))[0];

        Directory.Move(Path.Combine(library.Root(1), "A"), Path.Combine(library.Root(2), "A"));
        await library.ScanAsync();

        var after = Assert.Single(await Songs(library));
        Assert.Equal([(before.AlbumId!, after.AlbumId!)], library.Moves);
        Assert.Null(await library.Get<ILibraryCatalogue>().FindAlbumAsync(before.AlbumId!, Everything, Cancel));
    }

    [Fact]
    public async Task AFileWhoseTagsCannotBeReadIsListedWithoutThem()
    {
        await using var library = await TestLibrary.CreateAsync(postgres);
        library.Add(1, "broken-total.flac", 900, "title=Neg", "TRACKTOTAL=-7");

        await library.ScanAsync();

        Assert.Equal("broken-total", Assert.Single(await Songs(library)).Title);
    }

    [Fact]
    public async Task OddTextAndLongPathsDoNotEndAScan()
    {
        await using var library = await TestLibrary.CreateAsync(postgres);
        library.Add(1, "...And/odd.flac", 1000, "title=a\uFFFEb", "album=c\uFFFFd", "artist=e\uFDD0f");
        // Random, so no compression brings it within an index entry.
        var deep = string.Join('/', Enumerable.Range(0, 13)
            .Select(_ => Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(120))));
        library.Add(1, deep + "/long.flac", 1001, "title=Long");
        library.Add(1, ".hidden/no.flac", 1002, "title=Hidden");

        await library.ScanAsync();

        Assert.Equal(2, (await Songs(library)).Count);
        var found = await library.Get<ILibrarySearch>()
            .SearchSongsAsync(new SearchQuery("a\uFFFEb", 0, 10, Everything), Cancel);
        Assert.Single(found);
        var endless = string.Join(' ', Enumerable.Range(0, 5000));
        Assert.Empty(await library.Get<ILibrarySearch>()
            .SearchSongsAsync(new SearchQuery(endless, 0, 10, Everything), Cancel));
    }

    [Theory]
    [InlineData("flac")]
    [InlineData("mp3")]
    public async Task ANegativeNumberInATagIsNoNumberWhateverTheFormat(string suffix)
    {
        await using var library = await TestLibrary.CreateAsync(postgres);
        library.Add(1, "neg." + suffix, 1020, "title=Neg", "track=-3", "disc=-2", "bpm=-90", "date=-1999");

        await library.ScanAsync();

        var song = Assert.Single(await Songs(library));
        Assert.Null(song.Track);
        Assert.Null(song.Disc);
        Assert.Null(song.Bpm);
        Assert.Null(song.Year);
    }

    [Fact]
    public async Task SearchHoldsASongToEveryWordAskedHoweverManyThereAre()
    {
        await using var library = await TestLibrary.CreateAsync(postgres);
        var words = Enumerable.Range(0, 100).Select(number => "word" + number).ToList();
        library.Add(1, "long.flac", 1010, "title=" + string.Join(' ', words));
        await library.ScanAsync();
        var search = library.Get<ILibrarySearch>();

        Assert.Single(await search.SearchSongsAsync(new SearchQuery(string.Join(' ', words), 0, 10, Everything), Cancel));
        Assert.Empty(await search.SearchSongsAsync(new SearchQuery(string.Join(' ', words) + " missing", 0, 10, Everything), Cancel));
    }

    [Fact]
    public async Task KeepsAFileItCanNoLongerReadAndStopsWhereFfmpegWillNotStart()
    {
        await using var library = await TestLibrary.CreateAsync(postgres, roots: 2);
        var target = library.Add(1, "target.flac", 1100, "title=Target");
        var link = Path.Combine(library.Root(1), "link/linked.flac");
        var elsewhere = Path.Combine(library.Root(1), "..", "elsewhere.flac");
        File.Move(target, elsewhere);
        Directory.CreateDirectory(Path.GetDirectoryName(link)!);
        File.CreateSymbolicLink(link, elsewhere);
        var other = library.Add(1, "other.flac", 1101, "title=Other");
        library.Add(1, "Folder/in.flac", 1103, "title=In");
        var gone = library.Add(1, "gone.flac", 1104, "title=Gone");
        await library.ScanAsync();

        // A linked file and a folder that lead nowhere, an emptied file, a link to itself, and one
        // file really deleted, so the scan has something to write.
        File.Delete(elsewhere);
        await File.WriteAllBytesAsync(other, [], Cancel);
        var folder = Path.Combine(library.Root(1), "Folder");
        Directory.Delete(folder, recursive: true);
        Directory.CreateSymbolicLink(folder, Path.Combine(library.Root(1), "..", "nowhere"));
        File.CreateSymbolicLink(Path.Combine(library.Root(1), "loop.flac"), "loop.flac");
        File.Delete(gone);
        library.Add(1, "stays.flac", 1105, "title=Stays");
        await library.ScanAsync();
        Assert.Equal(["In", "Other", "Stays", "Target"], (await Songs(library)).Select(song => song.Title).Order());

        // Nothing left that can be read, while the other root gains a file the scan must write.
        File.Delete(Path.Combine(library.Root(1), "stays.flac"));
        library.Add(2, "other-root.flac", 1106, "title=Elsewhere");
        await library.ScanAsync();
        Assert.Equal(5, (await Songs(library)).Count);

        library.Options.FfmpegPath = "/nonexistent/ffmpeg";
        library.Add(1, "new.flac", 1102, "title=New");
        await library.ScanAsync();
        Assert.DoesNotContain(await Songs(library), song => song.Title == "New");
    }

    [Fact]
    public async Task HandsOverEmbeddedLyricsWithTheirOffsetAndBlankLines()
    {
        await using var library = await TestLibrary.CreateAsync(postgres);
        const string words = "lyrics=[offset:500]\n[00:01.00]one\n[00:02.00]\n[00:03.00]two";
        library.Add(1, "a.flac", 1200, "title=A", words);
        library.Add(1, "b.mp3", 1201, "title=B", words);
        await library.ScanAsync();

        foreach (var song in await Songs(library))
        {
            var track = Assert.Single((await library.Get<IMediaFiles>().FindSongLyricsAsync(song.Id, Everything, Cancel))!);
            Assert.Equal(TimeSpan.FromMilliseconds(500), track.Offset);
            Assert.Equal(["one", "", "two"], track.Lines.Select(line => line.Text));
        }
    }

    [Fact]
    public async Task ANameThatIsNotUtf8DoesNotEndAScanOrHideItsNeighbours()
    {
        await using var library = await TestLibrary.CreateAsync(postgres);
        var ok = library.Add(1, "ok.flac", 1300, "title=Ok");
        // .NET can neither make nor delete such a name; a shell can.
        const string odd = "\"$(dirname \"$0\")/$(printf 'x\\377.flac')\"";
        await ShellAsync("cp \"$0\" " + odd, ok);

        await library.ScanAsync();
        Assert.Equal("Ok", Assert.Single(await Songs(library)).Title);

        library.Add(1, "x\uFFFD.flac", 1301, "title=Twin");
        await library.ScanAsync();
        Assert.Equal(["Ok", "Twin"], (await Songs(library)).Select(song => song.Title).Order());
        await ShellAsync("rm " + odd, ok);
    }

    [Fact]
    public async Task SavesNewMusicWhileItReadsAndLeavesAMoveForTheEnd()
    {
        await using var library = await TestLibrary.CreateAsync(postgres);
        library.Options.CheckpointFiles = 1;
        library.Add(1, "a/moved.flac", 1400, "title=Moved", "album=Keeper");
        library.Add(1, "b-same-path.flac", 1403, "title=Old");
        await library.ScanAsync();
        var before = (await Songs(library)).Single(song => song.Title == "Moved");
        library.Add(1, "b-same-path.flac", 1404, "title=Replaced");

        Directory.Move(Path.Combine(library.Root(1), "a"), Path.Combine(library.Root(1), "b"));
        library.Add(1, "c/new.flac", 1401, "title=New");
        library.Add(1, "d/held-up.flac", 1402, "title=Last");

        // An ffmpeg that waits over the last file until told to go on.
        var go = Path.Combine(library.Root(1), "..", "go");
        var ffmpeg = Path.Combine(library.Root(1), "..", "ffmpeg");
        await File.WriteAllTextAsync(
            ffmpeg,
            $"#!/bin/sh\ncase \"$*\" in *held-up*) while [ ! -e '{go}' ]; do sleep 0.05; done;; esac\nexec ffmpeg \"$@\"\n",
            Cancel);
        await ShellAsync("chmod +x \"$0\"", ffmpeg);
        library.Options.FfmpegPath = ffmpeg;

        var scan = library.ScanAsync();
        for (var tries = 0; (await PathsAsync(library)).Count < 3 && tries < 200; tries++)
        {
            await Task.Delay(50, Cancel);
        }

        // The rows themselves, as a search shows one per audio: the move and the replaced file wait.
        Assert.Equal(["a/moved.flac", "b-same-path.flac", "c/new.flac"], await PathsAsync(library));
        Assert.Contains(await Songs(library), song => song.Title == "Old");
        Assert.Empty(library.Moves);

        await File.WriteAllTextAsync(go, "", Cancel);
        await scan;
        var after = await Songs(library);
        Assert.Equal(["b-same-path.flac", "b/moved.flac", "c/new.flac", "d/held-up.flac"], await PathsAsync(library));
        var moved = after.Single(song => song.Title == "Moved");
        Assert.Equal([(before.AlbumId!, moved.AlbumId!)], library.Moves);
    }

    [Fact]
    public async Task ACheckpointKeepsTheCoverOfAFolderThatMovedUntilTheScanEnds()
    {
        await using var library = await TestLibrary.CreateAsync(postgres);
        library.Options.CheckpointFiles = 1;
        library.Add(1, "a/moved.flac", 1410, "title=Moved", "album=Keeper");
        library.AddImage(1, "a/cover.jpg");
        await library.ScanAsync();
        Assert.True(Assert.Single(await Songs(library)).HasCover);

        Directory.Move(Path.Combine(library.Root(1), "a"), Path.Combine(library.Root(1), "b"));
        library.Add(1, "c/new.flac", 1411, "title=New");
        library.Add(1, "d/held-up.flac", 1412, "title=Last");
        var go = Path.Combine(library.Root(1), "..", "go");
        var ffmpeg = Path.Combine(library.Root(1), "..", "ffmpeg");
        await File.WriteAllTextAsync(
            ffmpeg,
            $"#!/bin/sh\ncase \"$*\" in *held-up*) while [ ! -e '{go}' ]; do sleep 0.05; done;; esac\nexec ffmpeg \"$@\"\n",
            Cancel);
        await ShellAsync("chmod +x \"$0\"", ffmpeg);
        library.Options.FfmpegPath = ffmpeg;

        var scan = library.ScanAsync();
        for (var tries = 0; (await PathsAsync(library)).Count < 2 && tries < 200; tries++)
        {
            await Task.Delay(50, Cancel);
        }

        Assert.Equal(["a/moved.flac", "c/new.flac"], await PathsAsync(library));
        Assert.All(await Songs(library), song => Assert.Equal(song.Title == "Moved", song.HasCover));

        await File.WriteAllTextAsync(go, "", Cancel);
        await scan;
        Assert.Equal(["b/moved.flac", "c/new.flac", "d/held-up.flac"], await PathsAsync(library));
        Assert.All(await Songs(library), song => Assert.Equal(song.Title == "Moved", song.HasCover));
    }

    [Fact]
    public async Task WritesOnlyTheRowsThatDiffer()
    {
        await using var library = await TestLibrary.CreateAsync(postgres);
        library.Add(1, "a/stays.flac", 1500, "title=Stays", "album=A", "artist=One");
        var changed = library.Add(1, "b/changes.flac", 1501, "title=Changes", "album=B", "artist=Two");
        await library.ScanAsync();
        var before = await VersionsAsync(library);
        var folders = library.Get<ILibraryFolders>();
        var first = await folders.GetLastChangedAsync(Cancel);

        await library.ScanAsync();
        Assert.Equal(before, await VersionsAsync(library));
        Assert.Equal(first, await folders.GetLastChangedAsync(Cancel));

        TestLibrary.Retag(changed, "title=Changed");
        await library.ScanAsync();
        var after = await VersionsAsync(library);
        Assert.Equal(before[0], after[0]);
        Assert.NotEqual(before[1], after[1]);
        var retagged = await folders.GetLastChangedAsync(Cancel);
        Assert.True(retagged > first);

        File.Delete(changed);
        await library.ScanAsync();
        Assert.Equal(["a/stays.flac"], await PathsAsync(library));
        var removed = await folders.GetLastChangedAsync(Cancel);
        Assert.True(removed > retagged);

        library.Add(1, "c/arrives.flac", 1502, "title=Arrives", "album=C");
        await library.ScanAsync();
        Assert.True(await folders.GetLastChangedAsync(Cancel) > removed);
    }

    [Fact]
    public async Task SavesWhatChangedAcrossSeveralBatchesAsOneScan()
    {
        await using var library = await TestLibrary.CreateAsync(postgres);
        library.Options.SaveBatchRows = 1;
        var kept = library.Add(1, "a/kept.flac", 1600, "title=Kept", "album=A", "artist=One");
        var gone = library.Add(1, "b/gone.flac", 1601, "title=Gone", "album=B", "artist=Two");
        library.Add(1, "c/same.flac", 1602, "title=Same", "album=C", "artist=Three");
        await library.ScanAsync();

        TestLibrary.Retag(kept, "title=Retagged");
        File.Delete(gone);
        library.Add(1, "d/one.flac", 1603, "title=One", "album=D", "artist=Four");
        library.Add(1, "e/two.flac", 1604, "title=Two", "album=E", "artist=Five");
        await library.ScanAsync();

        Assert.Equal(["a/kept.flac", "c/same.flac", "d/one.flac", "e/two.flac"], await PathsAsync(library));
        var titles = (await Songs(library)).Select(song => song.Title).Order().ToList();
        Assert.Equal(["One", "Retagged", "Same", "Two"], titles);
        var folders = library.Get<ILibraryCatalogue>();
        Assert.Equal(["Five", "Four", "One", "Three"], (await folders.GetArtistsAsync(Everything, Cancel)).Select(artist => artist.Name).Order());
    }

    private static async Task<List<string>> PathsAsync(TestLibrary library)
    {
        using var context = await library.Get<IDbContextFactory<LibraryDbContext>>().CreateDbContextAsync(Cancel);
        return (await context.Songs.Select(song => song.Path).ToListAsync(Cancel)).Order(StringComparer.Ordinal).ToList();
    }

    /// <summary>PostgreSQL's mark of the transaction that last wrote each song row.</summary>
    private static async Task<List<string>> VersionsAsync(TestLibrary library)
    {
        using var context = await library.Get<IDbContextFactory<LibraryDbContext>>().CreateDbContextAsync(Cancel);
        return await context.Database
            .SqlQueryRaw<string>("SELECT xmin::text AS \"Value\" FROM library.\"Songs\" ORDER BY \"Path\"")
            .ToListAsync(Cancel);
    }

    private static async Task ShellAsync(string command, string path)
    {
        using var shell = System.Diagnostics.Process.Start("/bin/sh", ["-c", command, path]);
        await shell.WaitForExitAsync(Cancel);
        Assert.Equal(0, shell.ExitCode);
    }

    private static Task<IReadOnlyList<Song>> Songs(TestLibrary library) =>
        library.Get<ILibrarySearch>().SearchSongsAsync(new SearchQuery("", 0, 100, Everything), Cancel);
}
