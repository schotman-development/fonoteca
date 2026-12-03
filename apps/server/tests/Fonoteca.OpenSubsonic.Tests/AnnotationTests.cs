using System.Text.Json;
using System.Xml.Linq;
using Fonoteca.Library.Browsing;
using Fonoteca.Listening.Plays;

namespace Fonoteca.OpenSubsonic.Tests;

public sealed class AnnotationTests
{
    private static readonly XNamespace Subsonic = "http://subsonic.org/restapi";

    private const string SignedIn = SurfaceUnderTest.SignedIn;

    private static readonly DateTimeOffset LastPlayed = new(2026, 2, 1, 8, 30, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("id=so-1", "so-1")]
    [InlineData("id=al-1", "al-1")]
    [InlineData("id=fo-2", "al-1")] // An album's folder stands for the album.
    [InlineData("id=ar-1", "ar-1")]
    [InlineData("id=fo-1", "fo-1")] // An artist's folder is not the artist of the tags.
    [InlineData("albumId=al-1&artistId=ar-1", "al-1 ar-1")]
    [InlineData("id=so-1&id=so-1&id=fo-2&albumId=al-1", "so-1 al-1")]
    public async Task StarHeartsWhatTheIdsStandFor(string query, string hearted)
    {
        var (answer, listening) = await CallAsync("star", query);

        Assert.Equal("ok", answer.GetProperty("status").GetString());
        var write = Assert.Single(listening.Writes);
        Assert.Equal(new SampleListening.Write("heart", SurfaceUnderTest.Username, hearted), write);
    }

    [Theory]
    [InlineData("star", "id=so-1&id=nothing")]
    [InlineData("star", "albumId=so-1")]
    [InlineData("star", "albumId=fo-2")]
    [InlineData("star", "id=so-1&artistId=al-1")]
    [InlineData("setRating", "id=nothing&rating=3")]
    [InlineData("scrobble", "id=so-1&id=al-1")]
    [InlineData("scrobble", "id=nothing&submission=false")]
    public async Task WhatTheLibraryDoesNotHoldIsRefusedWhole(string method, string query)
    {
        var (answer, listening) = await CallAsync(method, query);

        Assert.Equal(70, Code(answer));
        Assert.Empty(listening.Writes);
    }

    [Theory]
    [InlineData("unstar", "id=gone&albumId=gone-album", "unheart", "gone gone-album")]
    [InlineData("unstar", "id=fo-2", "unheart", "al-1 fo-2")]
    [InlineData("unstar", "id=so-1", "unheart", "so-1")]
    [InlineData("setRating", "id=gone&rating=0", "rate 0", "gone")]
    [InlineData("setRating", "id=fo-2&rating=0", "rate 0", "al-1 fo-2")]
    [InlineData("setRating", "id=fo-2&rating=5", "rate 5", "al-1")]
    [InlineData("setRating", "id=so-1&rating=1", "rate 1", "so-1")]
    public async Task MarksAreSetAndRemoved(string method, string query, string what, string ids)
    {
        var (answer, listening) = await CallAsync(method, query);

        Assert.Equal("ok", answer.GetProperty("status").GetString());
        var write = Assert.Single(listening.Writes);
        Assert.Equal(new SampleListening.Write(what, SurfaceUnderTest.Username, ids), write);
    }

    [Theory]
    [InlineData("setRating", "rating=3", 10)]
    [InlineData("setRating", "id=so-1", 10)]
    [InlineData("setRating", "id=so-1&rating=6", 0)]
    [InlineData("setRating", "id=so-1&rating=-1", 0)]
    [InlineData("setRating", "id=so-1&rating=high", 0)]
    [InlineData("scrobble", "", 10)]
    [InlineData("scrobble", "id=so-1&submission=maybe", 0)]
    [InlineData("scrobble", "id=so-1&time=yesterday", 0)]
    [InlineData("scrobble", "id=so-1&time=-1", 0)]
    [InlineData("scrobble", "id=so-1&time=999999999999999999", 0)]
    [InlineData("scrobble", "id=so-1&id=so-2&time=1000", 0)]
    public async Task ABadParameterRecordsNothing(string method, string query, int code)
    {
        var (answer, listening) = await CallAsync(method, query);

        Assert.Equal(code, Code(answer));
        Assert.Empty(listening.Writes);
    }

    [Fact]
    public async Task ASubmissionRecordsEachSongAtItsTime()
    {
        var (_, listening) = await CallAsync("scrobble", "id=so-1&id=so-2&time=1000&time=2000");

        Assert.Equal(
            [
                new Play("so-1", "al-1", DateTimeOffset.FromUnixTimeMilliseconds(1000)),
                new Play("so-2", null, DateTimeOffset.FromUnixTimeMilliseconds(2000)),
            ],
            listening.Recorded);
    }

    [Fact]
    public async Task ASubmissionWithoutATimeIsNow()
    {
        var (_, listening) = await CallAsync("scrobble", "id=so-1&submission=true");

        Assert.Equal(new Play("so-1", "al-1", SampleListening.Now), Assert.Single(listening.Recorded));
    }

    [Fact]
    public async Task ANotificationSaysTheFirstSongIsPlaying()
    {
        var (_, listening) = await CallAsync("scrobble", "id=so-1&id=so-2&submission=False");

        var write = Assert.Single(listening.Writes);
        Assert.Equal("playing on tests for 00:02:39.6000000", write.What);
        Assert.Equal("so-1", write.Ids);
    }

    [Theory]
    [InlineData("getSong", "id=so-1", "song", "so-1")]
    [InlineData("getAlbum", "id=al-1", "album", "al-1")]
    [InlineData("getAlbum", "id=al-1", "album.song.0", "so-1")]
    [InlineData("getArtist", "id=ar-1", "artist.album.0", "al-1")]
    [InlineData("getMusicDirectory", "id=fo-2", "directory.child.0", "so-1")]
    [InlineData("getMusicDirectory", "id=fo-1", "directory.child.0", "al-1")] // The album's folder.
    [InlineData("getAlbumList", "type=newest", "albumList.album.0", "al-1")]
    [InlineData("getAlbumList2", "type=newest", "albumList2.album.0", "al-1")]
    [InlineData("getRandomSongs", "", "randomSongs.song.0", "so-1")]
    [InlineData("getSongsByGenre", "genre=Rock", "songsByGenre.song.0", "so-1")]
    [InlineData("search2", "query=", "searchResult2.song.0", "so-1")]
    [InlineData("search2", "query=", "searchResult2.album.0", "al-1")]
    [InlineData("search3", "query=", "searchResult3.song.0", "so-1")]
    [InlineData("search3", "query=", "searchResult3.album.0", "al-1")]
    public async Task EveryAnswerCarriesTheCallersMarks(string method, string query, string path, string id)
    {
        await using var surface = await SurfaceUnderTest.StartAsync(listening: Marked(id));

        var item = At(await surface.GetJsonAsync(method, $"{SignedIn}&{query}"), path);

        Assert.Equal(SampleListening.Now, item.GetProperty("starred").GetDateTimeOffset());
        Assert.Equal(4, item.GetProperty("userRating").GetInt32());
        Assert.Equal(7, item.GetProperty("playCount").GetInt64());
        Assert.Equal(LastPlayed, item.GetProperty("played").GetDateTimeOffset());
    }

    [Theory]
    [InlineData("getArtists", "", "artists.index.0.artist.0", "ar-1")]
    [InlineData("getArtist", "id=ar-1", "artist", "ar-1")]
    [InlineData("search3", "query=", "searchResult3.artist.0", "ar-1")]
    [InlineData("getIndexes", "", "indexes.index.0.artist.0", "fo-1")]
    [InlineData("search2", "query=", "searchResult2.artist.0", "fo-1")]
    [InlineData("getMusicDirectory", "id=fo-1", "directory", "fo-1")]
    public async Task ArtistsCarryTheCallersHeartAndRating(string method, string query, string path, string id)
    {
        await using var surface = await SurfaceUnderTest.StartAsync(listening: Marked(id));

        var item = At(await surface.GetJsonAsync(method, $"{SignedIn}&{query}"), path);

        Assert.Equal(SampleListening.Now, item.GetProperty("starred").GetDateTimeOffset());
        Assert.Equal(4, item.GetProperty("userRating").GetInt32());
    }

    [Fact]
    public async Task MarksLeftOnAnAlbumsFolderCountWhereTheAlbumHasNone()
    {
        var listening = new SampleListening { Hearted = ["fo-2"], Ratings = new() { ["fo-2"] = 2 } };
        await using var surface = await SurfaceUnderTest.StartAsync(listening: listening);

        var album = At(await surface.GetJsonAsync("getAlbum", $"{SignedIn}&id=al-1"), "album");

        Assert.Equal(SampleListening.Now, album.GetProperty("starred").GetDateTimeOffset());
        Assert.Equal(2, album.GetProperty("userRating").GetInt32());
    }

    [Fact]
    public async Task NothingIsSaidOfWhatTheCallerNeverMarked()
    {
        await using var surface = await SurfaceUnderTest.StartAsync(listening: Marked("so-1", "al-1"));

        var asOther = await surface.GetAsync(
            $"/rest/getAlbum?{SignedIn.Replace("u=joe", "u=ann", StringComparison.Ordinal)}&id=al-1");
        var album = XDocument.Parse(asOther).Root!.Element(Subsonic + "album")!;

        foreach (var element in album.Elements(Subsonic + "song").Prepend(album))
        {
            Assert.Null(element.Attribute("starred"));
            Assert.Null(element.Attribute("userRating"));
            Assert.Null(element.Attribute("playCount"));
            Assert.Null(element.Attribute("played"));
        }
    }

    [Theory]
    [InlineData("unstar", "albumId=al-1", "unheart")]
    [InlineData("unstar", "id=al-1", "unheart")]
    [InlineData("setRating", "id=al-1&rating=0", "rate 0")]
    public async Task RemovingFromAnAlbumRemovesFromItsFolderToo(string method, string query, string what)
    {
        var (_, listening) = await CallAsync(method, query);

        Assert.Equal(new SampleListening.Write(what, SurfaceUnderTest.Username, "al-1 fo-2"), Assert.Single(listening.Writes));
    }

    [Theory]
    [InlineData("star", "id=fo-2", "heart", "fo-2")]
    [InlineData("star", "id=al-1&id=fo-2", "heart", "al-1 fo-2")]
    [InlineData("unstar", "id=fo-2", "unheart", "fo-2")]
    [InlineData("unstar", "albumId=al-1", "unheart", "al-1")]
    [InlineData("setRating", "id=fo-2&rating=3", "rate 3", "fo-2")]
    public async Task AFolderHoldingMoreThanTheAlbumKeepsItsOwnMarks(string method, string query, string what, string ids)
    {
        var listening = new SampleListening();
        await using var surface = await SurfaceUnderTest.StartAsync(library: Shared(), listening: listening);

        await surface.GetJsonAsync(method, $"{SignedIn}&{query}");

        Assert.Equal(new SampleListening.Write(what, SurfaceUnderTest.Username, ids), Assert.Single(listening.Writes));
    }

    [Fact]
    public async Task AFolderHoldingMoreThanTheAlbumLendsItNoMarks()
    {
        await using var surface = await SurfaceUnderTest.StartAsync(library: Shared(), listening: Marked("fo-2"));

        var album = At(await surface.GetJsonAsync("getAlbum", $"{SignedIn}&id=al-1"), "album");

        Assert.False(album.TryGetProperty("starred", out _));
        Assert.False(album.TryGetProperty("userRating", out _));
    }

    [Fact]
    public async Task AHeartOnAFolderHoldingMoreThanTheAlbumIsListedAsTheFoldersOwn()
    {
        var listening = new SampleListening { Hearted = ["fo-2", "al-1"] };
        await using var surface = await SurfaceUnderTest.StartAsync(library: Shared(), listening: listening);

        var starred = At(await surface.GetJsonAsync("getStarred", SignedIn), "starred");

        Assert.Equal("fo-2", Assert.Single(starred.GetProperty("artist").EnumerateArray()).GetProperty("id").GetString());
        Assert.Empty(starred.GetProperty("album").EnumerateArray());
    }

    [Fact]
    public async Task ATopFolderThatIsAnAlbumsOwnShowsTheAlbumsMarks()
    {
        var library = new SampleLibrary { AlbumFolder = new AlbumFolder("fo-1", null) };
        await using var surface = await SurfaceUnderTest.StartAsync(library: library, listening: Marked("al-1"));

        var folder = At(await surface.GetJsonAsync("getIndexes", SignedIn), "indexes.index.0.artist.0");

        Assert.Equal(4, folder.GetProperty("userRating").GetInt32());
    }

    [Fact]
    public async Task ADirectoryCarriesItsPlayCount()
    {
        await using var surface = await SurfaceUnderTest.StartAsync(listening: Marked("al-1"));

        var directory = At(await surface.GetJsonAsync("getMusicDirectory", $"{SignedIn}&id=fo-2"), "directory");

        Assert.Equal(7, directory.GetProperty("playCount").GetInt64());
    }

    [Fact]
    public async Task PlaylistAndNowPlayingEntriesCarryTheCallersMarks()
    {
        var listening = new SampleListening
        {
            Ratings = new() { ["so-1"] = 4 },
            Playing = [new PlayingNow(SurfaceUnderTest.Other, "so-1", SampleListening.Now, 1)],
        };
        await using var surface = await SurfaceUnderTest.StartAsync(listening: listening);

        var playing = At(await surface.GetJsonAsync("getNowPlaying", SignedIn), "nowPlaying.entry.0");
        var listed = At(
            await surface.GetJsonAsync("createPlaylist", $"{SignedIn}&name=Mix&songId=so-1"),
            "playlist.entry.0");

        Assert.Equal(4, playing.GetProperty("userRating").GetInt32());
        Assert.Equal(4, listed.GetProperty("userRating").GetInt32());
    }

    [Theory]
    [InlineData("id=so-1&id=so-2&time=1000")]
    [InlineData("id=so-1&time=1000&time=2000")]
    public async Task TimesThatDoNotMatchTheIdsAreSaidToBeSo(string query)
    {
        var (answer, _) = await CallAsync("scrobble", query);

        Assert.StartsWith(
            "There must be one time",
            answer.GetProperty("error").GetProperty("message").GetString(),
            StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null, 600)]
    [InlineData(0, 600)]
    [InlineData(90, 90)]
    public void NowPlayingLastsTheSongOrTenMinutes(int? songSeconds, int seconds)
    {
        TimeSpan? length = songSeconds is { } known ? TimeSpan.FromSeconds(known) : null;

        Assert.Equal(TimeSpan.FromSeconds(seconds), NowPlayingSpan.Of(length));
    }

    private static SampleLibrary Shared() => new() { AlbumFolder = null };

    /// <summary>The ids hearted now, rated 4 and played seven times.</summary>
    private static SampleListening Marked(params string[] ids) => new()
    {
        Hearted = ids,
        Ratings = ids.ToDictionary(id => id, _ => 4),
        Tallies = ids.ToDictionary(id => id, _ => new PlayTally(7, LastPlayed)),
    };

    private static async Task<(JsonElement Answer, SampleListening Listening)> CallAsync(string method, string query)
    {
        var listening = new SampleListening();
        await using var surface = await SurfaceUnderTest.StartAsync(listening: listening);
        return (await surface.GetJsonAsync(method, $"{SignedIn}&{query}"), listening);
    }

    private static JsonElement At(JsonElement answer, string path) => path.Split('.').Aggregate(
        answer,
        (element, step) => int.TryParse(step, out var place) ? element[place] : element.GetProperty(step));

    private static int Code(JsonElement answer) => answer.GetProperty("error").GetProperty("code").GetInt32();
}
