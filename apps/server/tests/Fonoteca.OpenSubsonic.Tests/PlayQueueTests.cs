using System.Text.Json;
using System.Xml.Linq;
using Fonoteca.Listening.PlayQueues;

namespace Fonoteca.OpenSubsonic.Tests;

public sealed class PlayQueueTests
{
    private static readonly XNamespace Subsonic = "http://subsonic.org/restapi";

    private const string SignedIn = SurfaceUnderTest.SignedIn;

    [Fact]
    public async Task ASavedQueueIsAnsweredAsSaved()
    {
        var listening = new SampleListening();
        await using var surface = await SurfaceUnderTest.StartAsync(listening: listening);

        await SaveAsync(surface, "id=so-1&id=so-2&id=so-1&current=so-2&position=1500");
        var queue = await GetAsync(surface, SignedIn);

        Assert.Equal(["so-1", "so-2", "so-1"], Entries(queue));
        Assert.Equal("so-2", queue.GetProperty("current").GetString());
        Assert.Equal(1500, queue.GetProperty("position").GetInt64());
        Assert.Equal(SurfaceUnderTest.Username, queue.GetProperty("username").GetString());
        Assert.Equal("tests", queue.GetProperty("changedBy").GetString());
        Assert.Equal(listening.GetUtcNow(), queue.GetProperty("changed").GetDateTimeOffset());
    }

    [Fact]
    public async Task AQueueIsTheCallersOwn()
    {
        await using var surface = await SurfaceUnderTest.StartAsync();

        await SaveAsync(surface, "id=so-1");
        var other = await GetAsync(surface, $"u={SurfaceUnderTest.Other}&p={SurfaceUnderTest.Password}&{SurfaceUnderTest.Common}");

        Assert.Empty(Entries(other));
        Assert.Equal(SurfaceUnderTest.Other, other.GetProperty("username").GetString());
    }

    [Fact]
    public async Task AQueueNeverSavedIsEmpty()
    {
        await using var surface = await SurfaceUnderTest.StartAsync();

        var queue = await GetAsync(surface, SignedIn);
        var xml = XDocument.Parse(await surface.GetAsync($"/rest/getPlayQueue?{SignedIn}"))
            .Root!.Element(Subsonic + "playQueue")!;

        Assert.Empty(Entries(queue));
        Assert.Equal(string.Empty, queue.GetProperty("changedBy").GetString());
        Assert.Equal(DateTimeOffset.MinValue, queue.GetProperty("changed").GetDateTimeOffset());
        Assert.False(queue.TryGetProperty("current", out _));
        Assert.False(queue.TryGetProperty("position", out _));
        Assert.Equal(SurfaceUnderTest.Username, (string?)xml.Attribute("username"));
        Assert.Empty(xml.Elements());
    }

    [Theory]
    [InlineData("id=so-2&id=so-1&position=7", "so-2", 7)]
    [InlineData("id=so-2&id=so-1&current=so-9&position=7", "so-2", 7)]
    [InlineData("id=so-1&current=so-1", "so-1", 0)]
    [InlineData("id=so-1&current=so-1&position=-5", "so-1", 0)]
    [InlineData("id=so-1&current=so-1&position=1.5", "so-1", 0)]
    [InlineData("id=so-1&current=so-1&position=5%00", "so-1", 0)]
    [InlineData("id=so-1&current=so-1&position=5000000000", "so-1", 5000000000)]
    public async Task CurrentAndPositionAreSettledOnSaving(string saved, string current, long position)
    {
        await using var surface = await SurfaceUnderTest.StartAsync();

        await SaveAsync(surface, saved);
        var queue = await GetAsync(surface, SignedIn);

        Assert.Equal(current, queue.GetProperty("current").GetString());
        Assert.Equal(position, queue.GetProperty("position").GetInt64());
    }

    [Fact]
    public async Task ASongNotHeldIsKeptButSkippedUntilTheLibraryHasIt()
    {
        var library = new SampleLibrary();
        library.Dropped.Add("so-2");
        await using var surface = await SurfaceUnderTest.StartAsync(library: library);

        await SaveAsync(surface, "id=so-1&id=so-2&id=so-9&current=so-2&position=900");
        var without = await GetAsync(surface, SignedIn);
        library.Dropped.Clear();
        var with = await GetAsync(surface, SignedIn);

        Assert.Equal(["so-1"], Entries(without));
        Assert.Equal("so-1", without.GetProperty("current").GetString());
        Assert.Equal(0, without.GetProperty("position").GetInt64());
        Assert.Equal(["so-1", "so-2"], Entries(with));
        Assert.Equal("so-2", with.GetProperty("current").GetString());
        Assert.Equal(900, with.GetProperty("position").GetInt64());
    }

    [Fact]
    public async Task ASongOutsideTheCallersFoldersIsNotShown()
    {
        var users = new SampleAccounts().With(SurfaceUnderTest.Username, account => account with { MusicRootIds = [2] });
        var library = new SampleLibrary { LivesInFirstRoot = true };
        await using var surface = await SurfaceUnderTest.StartAsync(users: users, library: library);

        await SaveAsync(surface, "id=so-1");
        var queue = await GetAsync(surface, SignedIn);

        Assert.Empty(Entries(queue));
    }

    [Fact]
    public async Task SavingNoSongsClearsTheQueue()
    {
        await using var surface = await SurfaceUnderTest.StartAsync();
        await SaveAsync(surface, "id=so-1");

        var car = $"u={SurfaceUnderTest.Username}&p={SurfaceUnderTest.Password}&v=1.16.1&c=car";
        await surface.GetJsonAsync("savePlayQueue", $"{car}&position=40");
        var queue = await GetAsync(surface, SignedIn);

        Assert.Empty(Entries(queue));
        Assert.False(queue.TryGetProperty("current", out _));
        Assert.False(queue.TryGetProperty("position", out _));
        Assert.Equal("car", queue.GetProperty("changedBy").GetString());
    }

    [Fact]
    public async Task ASongQueuedTwiceKeepsItsPlaceByIndex()
    {
        await using var surface = await SurfaceUnderTest.StartAsync();

        await surface.GetJsonAsync("savePlayQueueByIndex", $"{SignedIn}&id=so-1&id=so-2&id=so-1&currentIndex=2&position=30");
        var byIndex = await GetByIndexAsync(surface);
        var byId = await GetAsync(surface, SignedIn);

        Assert.Equal(2, byIndex.GetProperty("currentIndex").GetInt32());
        Assert.Equal(30, byIndex.GetProperty("position").GetInt64());
        Assert.Equal(["so-1", "so-2", "so-1"], Entries(byIndex));
        Assert.Equal("so-1", byId.GetProperty("current").GetString());

        await SaveAsync(surface, "id=so-2&id=so-1&id=so-1&current=so-1");

        Assert.Equal(1, (await GetByIndexAsync(surface)).GetProperty("currentIndex").GetInt32());
    }

    [Fact]
    public async Task TheIndexCountsOnlyTheSongsShown()
    {
        await using var surface = await SurfaceUnderTest.StartAsync();

        await surface.GetJsonAsync(
            "savePlayQueueByIndex",
            $"{SignedIn}&id=so-9&id=so-1&id=so-2&id=so-1&currentIndex=3&position=8");
        var queue = await GetByIndexAsync(surface);

        Assert.Equal(2, queue.GetProperty("currentIndex").GetInt32());
        Assert.Equal(8, queue.GetProperty("position").GetInt64());
    }

    [Theory]
    [InlineData("id=so-1")]
    [InlineData("id=so-1&currentIndex=1")]
    [InlineData("id=so-1&currentIndex=-1")]
    [InlineData("id=so-1&currentIndex=first")]
    [InlineData("id=so-1&currentIndex=0%00")]
    public async Task AnIndexMissingOrOutsideTheQueueIsRefused(string arguments)
    {
        await using var surface = await SurfaceUnderTest.StartAsync();
        await SaveAsync(surface, "id=so-2");

        var answer = await surface.GetJsonAsync("savePlayQueueByIndex", $"{SignedIn}&{arguments}");

        Assert.Equal(10, answer.GetProperty("error").GetProperty("code").GetInt32());
        Assert.Equal(["so-2"], Entries(await GetAsync(surface, SignedIn)));
    }

    [Fact]
    public async Task SavingNoSongsByIndexClearsTheQueue()
    {
        await using var surface = await SurfaceUnderTest.StartAsync();
        await SaveAsync(surface, "id=so-1");

        await surface.GetJsonAsync("savePlayQueueByIndex", SignedIn);
        var queue = await GetByIndexAsync(surface);

        Assert.Empty(Entries(queue));
        Assert.False(queue.TryGetProperty("currentIndex", out _));
        Assert.False(queue.TryGetProperty("position", out _));
    }

    [Theory]
    [InlineData("a,b,c,d", "b", "a,c,d", "c", 0)]
    [InlineData("a,b,c,d", "c", "a,b", "b", 0)]
    [InlineData("a,b,c,d", "b", "b,d", "b", 12)]
    [InlineData("a,b,c", "b", "", null, 0)]
    public void TheNextShownSongTakesTheCurrentOnesPlace(
        string songs,
        string current,
        string held,
        string? shownCurrent,
        long position)
    {
        var ids = songs.Split(',');
        var queue = new PlayQueueState(ids, Array.IndexOf(ids, current), 12);

        var shown = queue.ShownBy(held.Split(',').Contains);

        Assert.Equal(shownCurrent, shown.CurrentSongId);
        Assert.Equal(position, shown.PositionMilliseconds);
    }

    private static async Task SaveAsync(SurfaceUnderTest surface, string query) =>
        Assert.Equal("ok", (await surface.GetJsonAsync("savePlayQueue", $"{SignedIn}&{query}"))
            .GetProperty("status")
            .GetString());

    private static async Task<JsonElement> GetAsync(SurfaceUnderTest surface, string caller) =>
        (await surface.GetJsonAsync("getPlayQueue", caller)).GetProperty("playQueue");

    private static async Task<JsonElement> GetByIndexAsync(SurfaceUnderTest surface) =>
        (await surface.GetJsonAsync("getPlayQueueByIndex", SignedIn)).GetProperty("playQueueByIndex");

    private static IEnumerable<string?> Entries(JsonElement queue) =>
        queue.GetProperty("entry").EnumerateArray().Select(entry => entry.GetProperty("id").GetString());
}
