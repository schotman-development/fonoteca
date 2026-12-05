using Fonoteca.Library.Browsing;
using Fonoteca.Library.Similarity;

namespace Fonoteca.OpenSubsonic.Tests;

public sealed class SonicTests
{
    private const string SignedIn = SurfaceUnderTest.SignedIn;
    private const string Path = "startSongId=so-1&endSongId=so-1";

    private static CancellationToken Stop => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("getSonicSimilarTracks", "id=so-1")]
    [InlineData("findSonicPath", Path)]
    public async Task ASongNotAnalysedHasNoMatches(string method, string query)
    {
        await using var surface = await SurfaceUnderTest.StartAsync();

        var answer = await surface.GetJsonAsync(method, $"{SignedIn}&{query}");

        Assert.Equal(0, answer.GetProperty("sonicMatch").GetArrayLength());
    }

    [Theory]
    [InlineData("getSonicSimilarTracks", "id=nothing", 70)]
    [InlineData("getSonicSimilarTracks", "count=3", 10)]
    [InlineData("findSonicPath", "startSongId=so-1&endSongId=nothing", 70)]
    [InlineData("findSonicPath", "startSongId=nothing&endSongId=so-1", 70)]
    [InlineData("findSonicPath", "startSongId=so-1", 10)]
    [InlineData("findSonicPath", "endSongId=so-1", 10)]
    public async Task AnUnknownOrMissingSongIsRefused(string method, string query, int code)
    {
        await using var surface = await SurfaceUnderTest.StartAsync();

        var answer = await surface.GetJsonAsync(method, $"{SignedIn}&{query}");

        Assert.Equal(code, answer.GetProperty("error").GetProperty("code").GetInt32());
    }

    [Theory]
    [InlineData("getSonicSimilarTracks", "id=so-1", 10)]
    [InlineData("getSonicSimilarTracks", "id=so-1&count=3", 3)]
    [InlineData("getSonicSimilarTracks", "id=so-1&count=-3", 0)]
    [InlineData("getSonicSimilarTracks", "id=so-1&count=9000", 500)]
    [InlineData("findSonicPath", Path, 25)]
    [InlineData("findSonicPath", Path + "&count=1", 2)]
    [InlineData("findSonicPath", Path + "&count=9000", 500)]
    public async Task TheCountAskedForIsBounded(string method, string query, int count)
    {
        var sonic = new SampleSonic();
        await using var surface = await SurfaceUnderTest.StartAsync(sonic: sonic);

        await surface.GetJsonAsync(method, $"{SignedIn}&{query}");

        Assert.Equal(count, Assert.Single(sonic.AskedCounts));
    }

    [Fact]
    public async Task AMatchIsTheSongAndASimilarityInRange()
    {
        var song = await new SampleLibrary().FindSongAsync("so-1", MusicScope.Everything, Stop);
        var sonic = new SampleSonic
        {
            Answer = [new(song!, 0.5), new(song!, 7), new(song!, -3), new(song!, double.NaN)],
        };
        await using var surface = await SurfaceUnderTest.StartAsync(sonic: sonic);

        var matches = (await surface.GetJsonAsync("getSonicSimilarTracks", $"{SignedIn}&id=so-1"))
            .GetProperty("sonicMatch").EnumerateArray().ToList();

        Assert.All(matches, match => Assert.Equal("so-1", match.GetProperty("entry").GetProperty("id").GetString()));
        Assert.Equal([0.5, 1, -1, -1], matches.Select(match => match.GetProperty("similarity").GetDouble()));
    }
}
