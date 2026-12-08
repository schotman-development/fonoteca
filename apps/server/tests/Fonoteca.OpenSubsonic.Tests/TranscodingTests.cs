using System.Buffers.Binary;
using System.Net;
using System.Text;
using System.Text.Json;
using Fonoteca.Listening.Accounts;

namespace Fonoteca.OpenSubsonic.Tests;

public sealed class TranscodingTests
{
    private const string SignedIn = SurfaceUnderTest.SignedIn;
    private const string Song = "mediaId=so-1&mediaType=song";
    private const string PlaysWav = """{"directPlayProfiles":[{"containers":["wav"],"audioCodecs":[],"protocols":[]}]}""";

    private static CancellationToken Stop => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AFileTheClientPlaysComesAsItIs()
    {
        await using var surface = await SurfaceUnderTest.StartAsync();

        var decision = await DecideAsync(surface, PlaysWav);
        using var answer = await StreamAsync(surface, Word(decision), "&offset=10");

        Assert.True(decision.GetProperty("canDirectPlay").GetBoolean());
        Assert.False(decision.GetProperty("canTranscode").GetBoolean());
        var source = decision.GetProperty("sourceStream");
        Assert.Equal("pcm", source.GetProperty("codec").GetString());
        Assert.Equal(705_000, source.GetProperty("audioBitrate").GetInt32());
        Assert.Equal(SampleMedia.SongBytes, await answer.Content.ReadAsByteArrayAsync(Stop));
    }

    [Theory]
    [InlineData("mp3", "audio/mpeg", "ID3")]
    [InlineData("opus", "audio/ogg", "OggS")]
    [InlineData("flac", "audio/flac", "fLaC")]
    public async Task WhatWasDecidedIsWhatIsStreamed(string codec, string contentType, string start)
    {
        await using var surface = await SurfaceUnderTest.StartAsync();

        var decision = await DecideAsync(
            surface,
            $$"""{"transcodingProfiles":[{"container":"","audioCodec":"{{codec}}","protocol":"http"}]}""");
        using var answer = await StreamAsync(surface, Word(decision), "&offset=20");

        Assert.True(decision.GetProperty("canTranscode").GetBoolean());
        Assert.Equal(codec, decision.GetProperty("transcodeStream").GetProperty("codec").GetString());
        Assert.Equal(contentType, answer.Content.Headers.ContentType?.MediaType);
        var bytes = await answer.Content.ReadAsByteArrayAsync(Stop);
        Assert.Equal(start, Encoding.ASCII.GetString(bytes[..start.Length]));
    }

    [Fact]
    public async Task NothingAClientTakesIsSaidSoWithNoParameters()
    {
        await using var surface = await SurfaceUnderTest.StartAsync();

        var decision = await DecideAsync(surface, "{}");

        Assert.False(decision.GetProperty("canDirectPlay").GetBoolean());
        Assert.False(decision.GetProperty("canTranscode").GetBoolean());
        Assert.NotEmpty(decision.GetProperty("errorReason").GetString()!);
        Assert.False(decision.TryGetProperty("transcodeParams", out _));
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("""{"maxAudioBitrate":-1}""")]
    [InlineData("""{"maxAudioBitrate":"1"}""")]
    [InlineData("""{"directPlayProfiles":[null]}""")]
    [InlineData("""{"directPlayProfiles":[{"containers":[null]}]}""")]
    [InlineData("""{"directPlayProfiles":[{"protocols":["ftp"]}]}""")]
    [InlineData("""{"transcodingProfiles":[{"protocol":"HTTP"}]}""")]
    [InlineData("""{"codecProfiles":[{"type":"VideoCodec"}]}""")]
    [InlineData("""{"codecProfiles":[{"limitations":[{"name":"audioLoudness"}]}]}""")]
    [InlineData("""{"codecProfiles":[{"limitations":[{"comparison":"Below"}]}]}""")]
    [InlineData("""{"codecProfiles":[{"limitations":[{"name":"audioBitrate","comparison":"Equals","values":["a"]}]}]}""")]
    public async Task ABodyWithAValueTheSpecDoesNotNameIsRefused(string body)
    {
        await using var surface = await SurfaceUnderTest.StartAsync();

        var answer = await PostAsync(surface, $"{SignedIn}&{Song}", body);

        Assert.Equal(0, answer.GetProperty("error").GetProperty("code").GetInt32());
        Assert.StartsWith("Invalid client info", answer.GetProperty("error").GetProperty("message").GetString());
    }

    [Fact]
    public async Task ALimitWithPartsLeftOutIsNone()
    {
        await using var surface = await SurfaceUnderTest.StartAsync();

        var decision = await DecideAsync(
            surface,
            """
            {"directPlayProfiles":[{}],"codecProfiles":[{"name":"pcm","limitations":[
              {"comparison":"Equals","values":["1"],"required":true},
              {"name":"audioChannels","values":["2"],"required":true},
              {"name":"audioChannels","comparison":"Equals","required":true}]}]}
            """);

        Assert.True(decision.GetProperty("canDirectPlay").GetBoolean());
    }

    [Theory]
    [InlineData("mediaType=song", 10)]
    [InlineData("mediaId=so-1", 10)]
    [InlineData("mediaId=so-1&mediaType=video", 0)]
    [InlineData("mediaId=so-1&mediaType=podcast", 70)]
    [InlineData("mediaId=nothing&mediaType=song", 70)]
    [InlineData("mediaId=so-gone&mediaType=song", 70)]
    public async Task ADecisionAsksForASongTheLibraryHas(string query, int code)
    {
        await using var surface = await SurfaceUnderTest.StartAsync();

        var answer = await PostAsync(surface, $"{SignedIn}&{query}", "{}");

        Assert.Equal(code, answer.GetProperty("error").GetProperty("code").GetInt32());
    }

    [Fact]
    public async Task ADecisionIsOnlyPostedAndABodyOnlySoLong()
    {
        await using var surface = await SurfaceUnderTest.StartAsync();

        using var got = await surface.Client.GetAsync($"/rest/getTranscodeDecision?{SignedIn}&{Song}", Stop);
        var long_ = await PostAsync(surface, $"{SignedIn}&{Song}", $$"""{"name":"{{new string('x', 70_000)}}"}""");

        Assert.Equal(HttpStatusCode.MethodNotAllowed, got.StatusCode);
        Assert.Equal("failed", long_.GetProperty("status").GetString());
    }

    [Fact]
    public async Task WithoutTheStreamRoleNeitherAnswers()
    {
        var users = new SampleAccounts().With(
            SurfaceUnderTest.Username,
            account => account with { Roles = AccountRoles.Settings });
        await using var surface = await SurfaceUnderTest.StartAsync(users: users);

        var decision = await PostAsync(surface, $"{SignedIn}&{Song}", "{}");
        using var stream = await StreamAsync(surface, "anything");

        Assert.Equal(50, decision.GetProperty("error").GetProperty("code").GetInt32());
        Assert.Equal(HttpStatusCode.Forbidden, stream.StatusCode);
    }

    [Theory]
    [InlineData($"{SignedIn}&{Song}", HttpStatusCode.BadRequest)]
    [InlineData($"{SignedIn}&mediaType=song&transcodeParams=x", HttpStatusCode.BadRequest)]
    [InlineData($"u=joe&p=wrong&v=1.16.1&c=tests&{Song}&transcodeParams=x", HttpStatusCode.Unauthorized)]
    [InlineData($"v=1.16.1&c=tests&{Song}&transcodeParams=x", HttpStatusCode.Unauthorized)]
    [InlineData($"u=joe&v=1.16.1&c=tests&{Song}&transcodeParams=x", HttpStatusCode.Unauthorized)]
    [InlineData($"u=joe&p=sesame&c=tests&{Song}&transcodeParams=x", HttpStatusCode.BadRequest)]
    [InlineData($"{SignedIn}&mediaId=so-1&mediaType=video&transcodeParams=x", HttpStatusCode.BadRequest)]
    [InlineData($"{SignedIn}&mediaId=nothing&mediaType=song&transcodeParams=x", HttpStatusCode.NotFound)]
    [InlineData($"{SignedIn}&{Song}&transcodeParams=x", HttpStatusCode.Gone)]
    [InlineData($"{SignedIn}&{Song}&transcodeParams=raw.0....9999999999.00", HttpStatusCode.Gone)]
    public async Task AStreamRefusesWithAStatus(string query, HttpStatusCode status)
    {
        await using var surface = await SurfaceUnderTest.StartAsync();

        using var answer = await surface.Client.GetAsync($"/rest/getTranscodeStream?{query}", Stop);

        Assert.Equal(status, answer.StatusCode);
        Assert.Equal("text/plain", answer.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task ParametersHoldForOneSongForHalfADayAndNoLongerThanTheLimitAllows()
    {
        var listening = new SampleListening();
        var users = new SampleAccounts();
        await using var surface = await SurfaceUnderTest.StartAsync(listening: listening, users: users);
        var word = Word(await DecideAsync(surface, PlaysWav));

        using var other = await surface.Client.GetAsync(
            $"/rest/getTranscodeStream?{SignedIn}&mediaId=so-unmeasured&mediaType=song&transcodeParams={word}",
            Stop);
        users.With(SurfaceUnderTest.Username, account => account with { MaximumBitRateKbps = 128 });
        using var overLimit = await StreamAsync(surface, word);
        users.With(SurfaceUnderTest.Username, account => account with { MaximumBitRateKbps = 0 });
        listening.Elapsed = TimeSpan.FromHours(13);
        using var late = await StreamAsync(surface, word);

        Assert.Equal(HttpStatusCode.Gone, other.StatusCode);
        Assert.Equal(HttpStatusCode.Gone, overLimit.StatusCode);
        Assert.Equal(HttpStatusCode.Gone, late.StatusCode);
    }

    [Fact]
    public async Task WhatWasDecidedReachesTheEncoder()
    {
        await using var surface = await SurfaceUnderTest.StartAsync();
        const string Wide = "mediaId=so-wide&mediaType=song";

        var decision = (await PostAsync(surface, $"{SignedIn}&{Wide}", """
            {"transcodingProfiles":[{"audioCodec":"flac"}],"codecProfiles":[{"name":"flac","limitations":[
              {"name":"audioSamplerate","comparison":"LessThanEqual","values":["22050"],"required":true}]}]}
            """)).GetProperty("transcodeDecision");
        var bytes = await surface.Client.GetByteArrayAsync(
            $"/rest/getTranscodeStream?{SignedIn}&{Wide}&transcodeParams={Word(decision)}",
            Stop);

        // FLAC's STREAMINFO: 20 bits of rate, 3 of channels less one, 5 of depth less one.
        var packed = BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(18));
        Assert.Equal(22050u, packed >> 12);
        Assert.Equal(2u, ((packed >> 9) & 7) + 1);
        Assert.Equal(24u, ((packed >> 4) & 31) + 1);
    }

    [Fact]
    public async Task AnOffsetMovesATranscodeAndALoweredLimitEndsIt()
    {
        var users = new SampleAccounts();
        await using var surface = await SurfaceUnderTest.StartAsync(users: users);
        var word = Word(await DecideAsync(surface, """{"transcodingProfiles":[{"audioCodec":"mp3"}]}"""));

        using var whole = await StreamAsync(surface, word);
        using var rest = await StreamAsync(surface, word, "&offset=20");
        var wholeBytes = await whole.Content.ReadAsByteArrayAsync(Stop);
        var restBytes = await rest.Content.ReadAsByteArrayAsync(Stop);
        users.With(SurfaceUnderTest.Username, account => account with { MaximumBitRateKbps = 64 });
        using var overLimit = await StreamAsync(surface, word);

        Assert.True(restBytes.Length < wholeBytes.Length / 2);
        Assert.Equal(HttpStatusCode.Gone, overLimit.StatusCode);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AChangedFileEndsItsParameters(bool keepsItsTime)
    {
        await using var surface = await SurfaceUnderTest.StartAsync();
        const string Changing = "mediaId=so-changing&mediaType=song";
        var word = Word((await PostAsync(surface, $"{SignedIn}&{Changing}", PlaysWav))
            .GetProperty("transcodeDecision"));
        var url = $"/rest/getTranscodeStream?{SignedIn}&{Changing}&transcodeParams={word}";

        using var before = await surface.Client.GetAsync(url, Stop);
        if (keepsItsTime)
        {
            SampleMedia.ReplaceChangingSongKeepingItsTime();
        }
        else
        {
            SampleMedia.TouchChangingSong();
        }

        using var after = await surface.Client.GetAsync(url, Stop);

        Assert.Equal(HttpStatusCode.OK, before.StatusCode);
        Assert.Equal(HttpStatusCode.Gone, after.StatusCode);
    }

    private static string Word(JsonElement decision) => decision.GetProperty("transcodeParams").GetString()!;

    private static async Task<JsonElement> DecideAsync(SurfaceUnderTest surface, string body) =>
        (await PostAsync(surface, $"{SignedIn}&{Song}", body)).GetProperty("transcodeDecision");

    private static async Task<JsonElement> PostAsync(SurfaceUnderTest surface, string query, string body)
    {
        using var content = new StringContent(body, Encoding.UTF8, "application/json");
        using var answer = await surface.Client.PostAsync($"/rest/getTranscodeDecision?{query}&f=json", content, Stop);
        var text = await answer.Content.ReadAsStringAsync(Stop);
        return JsonDocument.Parse(text).RootElement.GetProperty("subsonic-response");
    }

    private static Task<HttpResponseMessage> StreamAsync(SurfaceUnderTest surface, string word, string more = "") =>
        surface.Client.GetAsync($"/rest/getTranscodeStream?{SignedIn}&{Song}&transcodeParams={word}{more}", Stop);
}
