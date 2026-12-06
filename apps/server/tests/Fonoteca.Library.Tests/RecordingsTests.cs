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
}
