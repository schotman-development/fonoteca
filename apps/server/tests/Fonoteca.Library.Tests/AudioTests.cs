using Fonoteca.Library.Browsing;
using Fonoteca.Library.Similarity;

namespace Fonoteca.Library.Tests;

public sealed class AudioTests(Postgres postgres)
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task SongsArePagedByIdWithTheFullPathOfOneFileEach()
    {
        await using var library = await TestLibrary.CreateAsync(postgres);
        library.Add(1, "Band/Album/01.flac", 200, "title=One");
        library.Add(1, "Band/Album/02.flac", 300, "title=Two");
        File.Copy(Path.Combine(library.Root(1), "Band/Album/01.flac"), Path.Combine(library.Root(1), "Band/Album/copy.flac"));
        await library.ScanAsync();
        var audio = library.Get<ILibraryAudio>();

        var first = await audio.GetSongFilesAsync(null, 1, Cancel);
        var rest = await audio.GetSongFilesAsync(first[0].SongId, 10, Cancel);

        var all = first.Concat(rest).ToList();
        Assert.Equal(2, all.Count);
        Assert.Equal(all.Select(song => song.SongId).Order(StringComparer.Ordinal), all.Select(song => song.SongId));
        Assert.All(all, song => Assert.True(File.Exists(song.Path)));
        Assert.Contains(all, song => song.Path == Path.Combine(library.Root(1), "Band/Album/01.flac"));
    }

    [Fact]
    public async Task OnlySongsWithinTheScopeAreNamed()
    {
        await using var library = await TestLibrary.CreateAsync(postgres, roots: 2);
        library.Add(1, "Band/Album/01.flac", 200, "title=One");
        library.Add(2, "Other/Album/01.flac", 300, "title=Two");
        await library.ScanAsync();

        var inRootTwo = await library.Get<ILibraryAudio>().GetSongIdsAsync(new MusicScope([2]), Cancel);

        var only = Assert.Single(inRootTwo);
        var song = await library.Get<ILibraryCatalogue>().FindSongAsync(only, MusicScope.Everything, Cancel);
        Assert.Equal("Two", song!.Title);
    }

    [Fact]
    public async Task EveryScanThatRunsToItsEndIsToldOf()
    {
        await using var library = await TestLibrary.CreateAsync(postgres);
        library.Add(1, "Band/Album/01.flac", 200, "title=One");

        await library.ScanAsync();
        await library.ScanAsync();

        Assert.Equal(2, library.ScansFinished);
    }
}
