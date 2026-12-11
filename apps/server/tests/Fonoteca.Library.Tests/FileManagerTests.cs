using Fonoteca.Library.Browsing;
using Fonoteca.Library.Catalogue;
using Fonoteca.Library.Organise;
using Fonoteca.Library.Writing;
using Microsoft.Extensions.DependencyInjection;

namespace Fonoteca.Library.Tests;

public sealed class FileManagerTests(Postgres postgres)
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static async Task<(TestLibrary Library, string FolderId, string AlbumId)> LibraryWithAnAlbumAsync(Postgres postgres)
    {
        var library = await TestLibrary.CreateAsync(postgres);
        library.Add(1, "Miles/Kind/01.flac", 210, "title=So What", "album=Kind", "artist=Miles");
        library.Add(1, "Miles/Kind/02.flac", 220, "title=Blue", "album=Kind", "artist=Miles");
        library.AddImage(1, "Miles/Kind/cover.jpg");
        await library.ScanAsync();
        var files = library.Get<ILibraryFiles>();
        var miles = (await files.FindFolderAsync(null, MusicScope.Everything, Cancel))!.Entries.Single();
        var kind = (await files.FindFolderAsync(miles.Id, MusicScope.Everything, Cancel))!.Entries.Single();
        return (library, kind.Id!, kind.AlbumId!);
    }

    private static Task<ManagedChange?> RenameAsync(TestLibrary library, string folder, string? name, string to) =>
        library.Get<IFileManager>().RenameAsync(folder, name, to, "chris", MusicScope.Everything, Cancel);

    private static async Task<ManageRefusal> RefusalOfAsync(Func<Task> act) =>
        (await Assert.ThrowsAsync<FileManagerRefusedException>(act)).Refusal;

    [Fact]
    public async Task AFileIsRenamedOnDiskAndTheScanThenHoldsItUnderTheNewNameWithTheSameSong()
    {
        var (library, folder, _) = await LibraryWithAnAlbumAsync(postgres);
        await using var _ = library;
        var before = (await library.Get<ILibrarySongs>().GetListAsync(new SongListQuery(MusicScope.Everything), Cancel)).Items.Select(song => song.Id).Order().ToList();

        var change = await RenameAsync(library, folder, "01.flac", "01 - So What.flac");
        await library.ScanAsync();

        Assert.Equal("Miles/Kind/01 - So What.flac", change!.Path);
        Assert.True(File.Exists(Path.Combine(library.Root(1), "Miles/Kind/01 - So What.flac")));
        Assert.False(File.Exists(Path.Combine(library.Root(1), "Miles/Kind/01.flac")));
        var after = (await library.Get<ILibrarySongs>().GetListAsync(new SongListQuery(MusicScope.Everything), Cancel)).Items.Select(song => song.Id).Order().ToList();
        Assert.Equal(before, after);
    }

    [Fact]
    public async Task ARenameThatWouldReplaceChangeAnExtensionOrLeaveTheFolderIsRefused()
    {
        var (library, folder, _) = await LibraryWithAnAlbumAsync(postgres);
        await using var _ = library;

        Assert.Equal(ManageRefusal.Exists, await RefusalOfAsync(() => RenameAsync(library, folder, "01.flac", "02.flac")));
        Assert.Equal(ManageRefusal.InvalidName, await RefusalOfAsync(() => RenameAsync(library, folder, "01.flac", "01.mp3")));
        Assert.Equal(ManageRefusal.InvalidName, await RefusalOfAsync(() => RenameAsync(library, folder, "01.flac", "../01.flac")));
        Assert.Equal(ManageRefusal.InvalidName, await RefusalOfAsync(() => RenameAsync(library, folder, "../Kind/01.flac", "x.flac")));
        Assert.Equal(ManageRefusal.NotOnDisk, await RefusalOfAsync(() => RenameAsync(library, folder, "missing.flac", "x.flac")));
        Assert.True(File.Exists(Path.Combine(library.Root(1), "Miles/Kind/01.flac")));
        Assert.Null(await RenameAsync(library, "fo-nothing", "01.flac", "x.flac"));
        Assert.Null(await library.Get<IFileManager>().RenameAsync(folder, "01.flac", "x.flac", "chris", new MusicScope([2]), Cancel));
    }

    [Fact]
    public async Task AFolderIsRenamedAsItselfWhenNoNameIsGiven()
    {
        var (library, folder, _) = await LibraryWithAnAlbumAsync(postgres);
        await using var _ = library;

        await RenameAsync(library, folder, null, "Kind of Blue (1959)");

        Assert.True(File.Exists(Path.Combine(library.Root(1), "Miles/Kind of Blue (1959)/01.flac")));
    }

    [Fact]
    public async Task APathBehindALinkedFolderOrOutsideTheRootIsNotResolved()
    {
        var (library, _, _) = await LibraryWithAnAlbumAsync(postgres);
        await using var _ = library;
        var outside = Directory.CreateTempSubdirectory("fonoteca-outside-").FullName;
        try
        {
            Directory.CreateSymbolicLink(Path.Combine(library.Root(1), "Miles/link"), outside);

            Assert.Null(DiskMoves.Resolve(library.Root(1), "Miles/link/secret.txt"));
            Assert.Null(DiskMoves.Resolve(library.Root(1), "../elsewhere/x.flac"));
            Assert.NotNull(DiskMoves.Resolve(library.Root(1), "Miles/Kind/01.flac"));
        }
        finally
        {
            Directory.Delete(outside, recursive: true);
        }
    }

    [Fact]
    public async Task TrashMovesToTheTrashOutsideTheLibraryDropsTheRowsAndUndoPutsItBack()
    {
        var (library, folder, albumId) = await LibraryWithAnAlbumAsync(postgres);
        await using var _ = library;

        var change = await library.Get<IFileManager>().TrashAsync(folder, "01.flac", "chris", MusicScope.Everything, Cancel);

        Assert.False(File.Exists(Path.Combine(library.Root(1), "Miles/Kind/01.flac")));
        Assert.Single(Directory.EnumerateFiles(library.Trash, "01.flac", SearchOption.AllDirectories));
        Assert.Single((await library.Get<ILibrarySongs>().GetListAsync(new SongListQuery(MusicScope.Everything), Cancel)).Items);
        var undo = await library.Get<ILibraryWriting>().UndoAsync(albumId, change!.EntryId, MusicScope.Everything, Cancel);
        await library.ScanAsync();

        Assert.Equal([change.EntryId], undo!.Undone);
        Assert.True(File.Exists(Path.Combine(library.Root(1), "Miles/Kind/01.flac")));
        Assert.Equal(2, (await library.Get<ILibrarySongs>().GetListAsync(new SongListQuery(MusicScope.Everything), Cancel)).Items.Count);
    }

    [Fact]
    public async Task AFolderCanBeTrashedWholeAndNothingIsEverDeleted()
    {
        var (library, folder, _) = await LibraryWithAnAlbumAsync(postgres);
        await using var _ = library;

        await library.Get<IFileManager>().TrashAsync(folder, null, "chris", MusicScope.Everything, Cancel);

        Assert.False(Directory.Exists(Path.Combine(library.Root(1), "Miles/Kind")));
        Assert.Equal(3, Directory.EnumerateFiles(library.Trash, "*", SearchOption.AllDirectories).Count());
    }

    [Fact]
    public async Task WithNoTrashFolderSetNothingIsTrashedAndATrashInsideAMusicRootIsRefusedAtStart()
    {
        var (library, folder, _) = await LibraryWithAnAlbumAsync(postgres);
        await using var _ = library;
        library.Options.TrashPath = null;

        Assert.Equal(ManageRefusal.NoTrash, await RefusalOfAsync(() => library.Get<IFileManager>().TrashAsync(folder, "01.flac", "chris", MusicScope.Everything, Cancel)));
        Assert.True(File.Exists(Path.Combine(library.Root(1), "Miles/Kind/01.flac")));

        var options = new LibraryOptions { TrashPath = Path.Combine(library.Root(1), "trash") };
        options.Roots.Add(new RootOptions { Id = 1, Name = "One", Path = library.Root(1) });
        Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddLibrary(options, "Host=localhost"));
    }

    [Fact]
    public async Task AnUploadArrivesWholeUnderASanitisedNameAndUndoPutsItInTheTrash()
    {
        var (library, folder, albumId) = await LibraryWithAnAlbumAsync(postgres);
        await using var _ = library;
        var manager = library.Get<IFileManager>();

        var change = await manager.UploadAsync(folder, "..\\evil/booklet-01.jpg", new MemoryStream([1, 2, 3]), 3, "chris", MusicScope.Everything, Cancel);

        Assert.Equal("Miles/Kind/booklet-01.jpg", change!.Path);
        Assert.Equal([1, 2, 3], File.ReadAllBytes(Path.Combine(library.Root(1), "Miles/Kind/booklet-01.jpg")));
        Assert.Equal(ManageRefusal.Exists, await RefusalOfAsync(() => manager.UploadAsync(folder, "booklet-01.jpg", new MemoryStream([9]), 1, "chris", MusicScope.Everything, Cancel)));
        Assert.Equal(ManageRefusal.Failed, await RefusalOfAsync(() => manager.UploadAsync(folder, "short.jpg", new MemoryStream([1]), 5, "chris", MusicScope.Everything, Cancel)));
        Assert.False(File.Exists(Path.Combine(library.Root(1), "Miles/Kind/short.jpg")));
        Assert.Empty(Directory.EnumerateFiles(Path.Combine(library.Root(1), "Miles/Kind"), ".fonoteca-*"));

        var undo = await library.Get<ILibraryWriting>().UndoAsync(albumId, change.EntryId, MusicScope.Everything, Cancel);

        Assert.Equal([change.EntryId], undo!.Undone);
        Assert.False(File.Exists(Path.Combine(library.Root(1), "Miles/Kind/booklet-01.jpg")));
        Assert.Single(Directory.EnumerateFiles(library.Trash, "booklet-01.jpg", SearchOption.AllDirectories));
    }
}
