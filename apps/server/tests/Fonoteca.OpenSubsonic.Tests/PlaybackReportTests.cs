using System.Text.Json;
using System.Xml.Linq;
using Fonoteca.Listening.Plays;

namespace Fonoteca.OpenSubsonic.Tests;

public sealed class PlaybackReportTests
{
    private static readonly XNamespace Subsonic = "http://subsonic.org/restapi";

    private const string SignedIn = SurfaceUnderTest.SignedIn;
    private const string Valid = "mediaId=so-1&mediaType=song&positionMs=1500&state=playing";

    [Theory]
    [InlineData("starting", PlaybackState.Starting)]
    [InlineData("playing", PlaybackState.Playing)]
    [InlineData("paused", PlaybackState.Paused)]
    [InlineData("stopped", PlaybackState.Stopped)]
    public async Task AReportIsPassedOnAsGiven(string state, PlaybackState expected)
    {
        var (answer, listening) = await CallAsync(
            $"mediaId=so-1&mediaType=song&positionMs=1500&state={state}&playbackRate=1.25&ignoreScrobble=true");

        Assert.Equal("ok", answer.GetProperty("status").GetString());
        var report = Assert.Single(listening.Reports);
        Assert.Equal("so-1", report.SongId);
        Assert.Equal("al-1", report.AlbumId);
        Assert.NotNull(report.SongLength);
        Assert.Equal("tests", report.PlayerName);
        Assert.Equal(new PlaybackTimeline(expected, TimeSpan.FromMilliseconds(1500), 1.25), report.Timeline);
        Assert.True(report.IsScrobbleIgnored);
    }

    [Theory]
    [InlineData("")]
    [InlineData("&playbackRate=")]
    [InlineData("&playbackRate=fast")]
    public async Task TheSpeedIsNormalAndTheStopCountsUnlessSaidOtherwise(string extra)
    {
        var (_, listening) = await CallAsync(Valid + extra);

        var report = Assert.Single(listening.Reports);
        Assert.Equal(1, report.Timeline.Rate);
        Assert.False(report.IsScrobbleIgnored);
    }

    [Fact]
    public async Task APositionBeyondAnySongIsHeld()
    {
        var (_, listening) = await CallAsync(
            $"mediaId=so-1&mediaType=song&state=playing&positionMs={long.MaxValue}");

        Assert.Equal(TimeSpan.FromDays(1), Assert.Single(listening.Reports).Timeline.Position);
    }

    [Theory]
    [InlineData("9223372036854775808")]
    [InlineData("%2B99999999999999999999999999")]
    public async Task APositionBeyondALongIsHeldLikeAnyOtherBeyondASong(string position)
    {
        var (answer, listening) = await CallAsync($"mediaId=so-1&mediaType=song&state=playing&positionMs={position}");

        Assert.Equal("ok", answer.GetProperty("status").GetString());
        Assert.Equal(TimeSpan.FromDays(1), Assert.Single(listening.Reports).Timeline.Position);
    }

    [Theory]
    [InlineData("mediaType=song&positionMs=0&state=playing", 10)]
    [InlineData("mediaId=so-1&positionMs=0&state=playing", 10)]
    [InlineData("mediaId=so-1&mediaType=song&state=playing", 10)]
    [InlineData("mediaId=so-1&mediaType=song&positionMs=0", 10)]
    [InlineData("mediaId=nothing&mediaType=song&positionMs=0&state=stopped", 70)]
    [InlineData("mediaId=al-1&mediaType=song&positionMs=0&state=playing", 70)]
    [InlineData("mediaId=so-1&mediaType=podcast&positionMs=0&state=playing", 70)]
    [InlineData("mediaId=so-1&mediaType=video&positionMs=0&state=playing", 0)]
    [InlineData("mediaId=so-1&mediaType=song&positionMs=-1&state=playing", 0)]
    [InlineData("mediaId=so-1&mediaType=song&positionMs=1.5&state=playing", 0)]
    [InlineData("mediaId=so-1&mediaType=song&positionMs=-9223372036854775809&state=playing", 0)]
    [InlineData("mediaId=so-1&mediaType=song&positionMs=99999999999999999999x&state=playing", 0)]
    [InlineData("mediaId=so-1&mediaType=song&positionMs=0&state=Playing", 0)]
    [InlineData("mediaId=so-1&mediaType=song&positionMs=0&state=expired", 0)]
    [InlineData(Valid + "&playbackRate=0", 0)]
    [InlineData(Valid + "&playbackRate=-1", 0)]
    [InlineData(Valid + "&playbackRate=NaN", 0)]
    [InlineData(Valid + "&playbackRate=1e999", 0)]
    [InlineData(Valid + "&ignoreScrobble=yes", 0)]
    public async Task ABadReportIsRefusedAndNotPassedOn(string query, int code)
    {
        var (answer, listening) = await CallAsync(query);

        Assert.Equal(code, answer.GetProperty("error").GetProperty("code").GetInt32());
        Assert.Empty(listening.Reports);
    }

    [Fact]
    public async Task NowPlayingCarriesTheTimelineWhereThereIsOne()
    {
        var timeline = new PlaybackTimeline(PlaybackState.Paused, TimeSpan.FromMilliseconds(120000.9), 1.5);
        var listening = new SampleListening
        {
            Playing =
            [
                new PlayingNow("ann", "so-1", SampleListening.Now, 1, "phone", timeline),
                new PlayingNow("cat", "so-1", SampleListening.Now, 2),
            ],
        };
        await using var surface = await SurfaceUnderTest.StartAsync(listening: listening);

        var json = await surface.GetJsonAsync("getNowPlaying", SignedIn);
        var xml = XDocument.Parse(await surface.GetAsync($"/rest/getNowPlaying?{SignedIn}"));

        var entries = json.GetProperty("nowPlaying").GetProperty("entry");
        Assert.Equal("paused", entries[0].GetProperty("state").GetString());
        Assert.Equal(120000, entries[0].GetProperty("positionMs").GetInt64());
        Assert.Equal(1.5, entries[0].GetProperty("playbackRate").GetDouble());
        Assert.False(entries[1].TryGetProperty("state", out _));
        Assert.False(entries[1].TryGetProperty("positionMs", out _));
        Assert.False(entries[1].TryGetProperty("playbackRate", out _));
        var first = xml.Root!.Element(Subsonic + "nowPlaying")!.Elements(Subsonic + "entry").First();
        Assert.Equal("120000", first.Attribute("positionMs")!.Value);
        Assert.Equal("1.5", first.Attribute("playbackRate")!.Value);
    }

    private static async Task<(JsonElement Answer, SampleListening Listening)> CallAsync(string query)
    {
        var listening = new SampleListening();
        await using var surface = await SurfaceUnderTest.StartAsync(listening: listening);
        var answer = await surface.GetJsonAsync("reportPlayback", $"{SignedIn}&{query}");
        return (answer, listening);
    }
}
