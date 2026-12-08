using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Fonoteca.Library.Browsing;
using Fonoteca.Library.Retrieval;
using Fonoteca.Library.Transcoding;

namespace Fonoteca.OpenSubsonic.Tests;

public sealed class RetrievalTests
{
    private const string SignedIn = SurfaceUnderTest.SignedIn;

    private static CancellationToken Stop => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(null, 0, 320, "opus", 128)]
    [InlineData("mp3", 0, 320, "mp3", 192)]
    [InlineData("raw", 0, 320, "opus", 128)]
    [InlineData(null, 0, 64, "opus", 64)]
    [InlineData("mp3", 96, 320, "mp3", 96)]
    [InlineData("mp3", 320, 96, "mp3", 96)]
    public void AListenersCeilingOnlyLowersTheBitrate(string? format, int maximum, int ceiling, string to, int kbps)
    {
        var choice = TranscodeChoice.For(new SongFile("/x", "flac", "audio/flac", 900), format, maximum, ceiling);

        Assert.Equal((to, kbps), (choice!.Format.Suffix, choice.Kbps));
    }

    [Theory]
    [InlineData("flac", 900, null, 0, null, 0)]
    [InlineData("flac", 900, "raw", 128, null, 0)]
    [InlineData("flac", 900, "flac", 0, null, 0)]
    [InlineData("flac", 900, null, 900, null, 0)]
    [InlineData("flac", 900, null, 128, "opus", 128)]
    [InlineData("flac", 900, "mp3", 0, "mp3", 192)]
    [InlineData("flac", 900, "AAC", 0, "aac", 256)]
    [InlineData("flac", 900, "ogg", 0, "opus", 128)]
    [InlineData("flac", 900, "mp3", 9000, "mp3", 320)]
    [InlineData("flac", 900, null, 1, "opus", 32)]
    [InlineData("flac", 900, null, -5, null, 0)]
    [InlineData("mp3", 320, "mp3", 128, "mp3", 128)]
    [InlineData("mp3", 128, "mp3", 192, null, 0)]
    [InlineData("mp3", null, null, 192, "opus", 192)]
    public void TheFileIsTurnedIntoWhatTheClientCanTake(
        string suffix,
        int? kbps,
        string? format,
        int maximum,
        string? expected,
        int expectedKbps)
    {
        var choice = TranscodeChoice.For(new SongFile("/x", suffix, "audio/x", kbps), format, maximum);

        Assert.Equal(expected, choice?.Format.Suffix);
        Assert.Equal(expectedKbps, choice?.Kbps ?? 0);
    }

    [Theory]
    [InlineData("stream", "id=so-1")]
    [InlineData("stream", "id=so-1&format=raw&maxBitRate=64")]
    [InlineData("download", "id=so-1&maxBitRate=64&format=mp3")]
    public async Task TheFileIsSentAsItIs(string method, string query)
    {
        await using var surface = await SurfaceUnderTest.StartAsync();

        using var answer = await GetAsync(surface, $"{method}?{SignedIn}&{query}");

        Assert.Equal("audio/wav", answer.Content.Headers.ContentType?.MediaType);
        Assert.Equal(SampleMedia.SongBytes, await answer.Content.ReadAsByteArrayAsync(Stop));
        Assert.Equal("nosniff", Assert.Single(answer.Headers.GetValues("X-Content-Type-Options")));
    }

    [Fact]
    public async Task ADownloadNamesTheFileAndAStreamDoesNot()
    {
        await using var surface = await SurfaceUnderTest.StartAsync();

        using var download = await GetAsync(surface, $"download?{SignedIn}&id=so-1");
        using var stream = await GetAsync(surface, $"stream?{SignedIn}&id=so-1");

        Assert.Equal("sample song.wav", download.Content.Headers.ContentDisposition?.FileNameStar);
        Assert.Null(stream.Content.Headers.ContentDisposition);
    }

    [Fact]
    public async Task APartOfTheFileCanBeAskedFor()
    {
        await using var surface = await SurfaceUnderTest.StartAsync();
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/rest/stream?{SignedIn}&id=so-1");
        request.Headers.Range = new RangeHeaderValue(4, 7);

        using var answer = await surface.Client.SendAsync(request, Stop);

        Assert.Equal(HttpStatusCode.PartialContent, answer.StatusCode);
        Assert.Equal(SampleMedia.SongBytes[4..8], await answer.Content.ReadAsByteArrayAsync(Stop));
    }

    [Theory]
    [InlineData("items=0-5")]
    [InlineData("foo=0-5")]
    [InlineData("bytesx=0-5")]
    public async Task ARangeInAnotherUnitIsIgnored(string range)
    {
        await using var surface = await SurfaceUnderTest.StartAsync();
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/rest/stream?{SignedIn}&id=so-1");
        request.Headers.TryAddWithoutValidation("Range", range);

        using var answer = await surface.Client.SendAsync(request, Stop);

        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
    }

    [Fact]
    public async Task ACurrentCopyIsResumed()
    {
        await using var surface = await SurfaceUnderTest.StartAsync();
        using var first = await GetAsync(surface, $"stream?{SignedIn}&id=so-1");
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/rest/stream?{SignedIn}&id=so-1");
        request.Headers.Range = new RangeHeaderValue(4, 7);
        request.Headers.IfRange = new RangeConditionHeaderValue(first.Content.Headers.LastModified!.Value);

        using var answer = await surface.Client.SendAsync(request, Stop);

        Assert.Equal(HttpStatusCode.PartialContent, answer.StatusCode);
    }

    [Theory]
    [InlineData("x")]
    [InlineData("\"abc\"")]
    [InlineData("W/\"abc\"")]
    [InlineData("Mon, 01 Jan 1990 00:00:00 GMT")]
    [InlineData("Fri, 01 Jan 2100 00:00:00 GMT")]
    public async Task AStaleCopyGetsTheWholeFile(string ifRange)
    {
        await using var surface = await SurfaceUnderTest.StartAsync();
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/rest/stream?{SignedIn}&id=so-1");
        request.Headers.Range = new RangeHeaderValue(4, 7);
        request.Headers.TryAddWithoutValidation("If-Range", ifRange);

        using var answer = await surface.Client.SendAsync(request, Stop);

        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
        Assert.Equal(SampleMedia.SongBytes, await answer.Content.ReadAsByteArrayAsync(Stop));
    }

    [Theory]
    [InlineData("opus", 32)]
    [InlineData("opus", 320)] // More than libopus takes for the sample's one channel.
    [InlineData("opus", 64)]
    [InlineData("mp3", 64)]
    [InlineData("aac", 64)]
    public async Task ATranscodeKeepsToTheBitrateAsked(string format, int kbps)
    {
        await using var surface = await SurfaceUnderTest.StartAsync();

        using var answer = await GetAsync(surface, $"stream?{SignedIn}&id=so-1&format={format}&maxBitRate={kbps}");
        var bytes = await answer.Content.ReadAsByteArrayAsync(Stop);

        Assert.InRange(bytes.Length * 8 / SampleMedia.Seconds / 1000, 1, kbps * 5 / 4);
    }

    [Theory]
    [InlineData("format=mp3", "audio/mpeg", "ID3")]
    [InlineData("maxBitRate=64", "audio/ogg", "OggS")]
    public async Task AStreamIsTranscoded(string query, string contentType, string start)
    {
        await using var surface = await SurfaceUnderTest.StartAsync();

        using var answer = await GetAsync(surface, $"stream?{SignedIn}&id=so-1&{query}");
        var bytes = await answer.Content.ReadAsByteArrayAsync(Stop);

        Assert.Equal(contentType, answer.Content.Headers.ContentType?.MediaType);
        Assert.Equal(start, System.Text.Encoding.ASCII.GetString(bytes, 0, start.Length));
        Assert.InRange(bytes.Length, 20_000, SampleMedia.SongBytes.Length / 3);
    }

    [Theory]
    [InlineData(null, 25, null)]
    [InlineData(0, 25, null)]
    [InlineData(-3, 25, null)]
    [InlineData(10, 25, 10)]
    [InlineData(25, 25, null)]
    [InlineData(99, 25, null)]
    [InlineData(99, null, 99)]
    [InlineData(99, 0, 99)]
    public void ATranscodeStartsWithinTheSong(int? seconds, int? length, int? start)
    {
        var duration = length is { } known ? TimeSpan.FromSeconds(known) : (TimeSpan?)null;

        Assert.Equal(start, (int?)TranscodeStart.At(seconds, duration)?.TotalSeconds);
    }

    [Theory]
    [InlineData("timeOffset=20", 5)]
    [InlineData("timeOffset=25", 25)]
    [InlineData("timeOffset=soon", 25)]
    public async Task ATranscodeCanStartLater(string query, int seconds)
    {
        await using var surface = await SurfaceUnderTest.StartAsync();

        using var answer = await GetAsync(surface, $"stream?{SignedIn}&id=so-1&format=mp3&maxBitRate=64&{query}");
        var bytes = await answer.Content.ReadAsByteArrayAsync(Stop);

        // 8,000 bytes a second at 64 kbps.
        Assert.InRange(bytes.Length, (seconds - 1) * 8000, (seconds + 1) * 8000);
    }

    [Fact]
    public async Task TheOriginalIsSentWholeWhateverTheOffset()
    {
        await using var surface = await SurfaceUnderTest.StartAsync();

        using var answer = await GetAsync(surface, $"stream?{SignedIn}&id=so-1&timeOffset=20");

        Assert.Equal(SampleMedia.SongBytes, await answer.Content.ReadAsByteArrayAsync(Stop));
    }

    [Theory]
    [InlineData("stream", "id=nothing", 70)]
    [InlineData("stream", "id=so-gone", 70)]
    [InlineData("stream", "", 10)]
    [InlineData("download", "id=al-1", 70)]
    [InlineData("getCoverArt", "id=nothing", 70)]
    [InlineData("getCoverArt", "", 10)]
    [InlineData("getAvatar", "username=ann", 70)]
    [InlineData("getAvatar", "", 10)]
    [InlineData("hls.m3u8", "id=nothing", 70)]
    [InlineData("hls.m3u8", "id=so-unmeasured", 0)]
    [InlineData("hls.m3u8", "id=so-1&bitRate=fast", 0)]
    public async Task ARefusalIsTheEnvelope(string method, string query, int code)
    {
        await using var surface = await SurfaceUnderTest.StartAsync();

        using var xml = await GetAsync(surface, $"{method}?{SignedIn}&{query}");
        var json = await surface.GetJsonAsync(method, $"{SignedIn}&{query}");

        Assert.Equal("text/xml", xml.Content.Headers.ContentType?.MediaType);
        Assert.Equal(code, json.GetProperty("error").GetProperty("code").GetInt32());
    }

    [Theory]
    [InlineData("stream", "id=so-1")]
    [InlineData("download", "id=so-1")]
    [InlineData("getCoverArt", "id=al-1")]
    [InlineData("hls.m3u8", "id=so-1")]
    public async Task NothingIsSentToWhoHasNotSignedIn(string method, string query)
    {
        await using var surface = await SurfaceUnderTest.StartAsync();

        var json = await surface.GetJsonAsync(method, $"u=joe&p=wrong&{SurfaceUnderTest.Common}&{query}");

        Assert.Equal(40, json.GetProperty("error").GetProperty("code").GetInt32());
    }

    [Theory]
    [InlineData("", null)]
    [InlineData("&size=300", 300)]
    [InlineData("&size=0", null)]
    [InlineData("&size=big", null)]
    public async Task ACoverIsSentAtTheSizeAsked(string size, int? asked)
    {
        var media = new SampleMedia();
        await using var surface = await SurfaceUnderTest.StartAsync(media: media);

        using var answer = await GetAsync(surface, $"getCoverArt?{SignedIn}&id=al-1{size}");

        Assert.Equal("image/png", answer.Content.Headers.ContentType?.MediaType);
        Assert.Equal(SampleMedia.Picture, await answer.Content.ReadAsByteArrayAsync(Stop));
        Assert.Equal(asked, Assert.Single(media.AskedSizes));
    }

    [Fact]
    public async Task AnAvatarIsSent()
    {
        await using var surface = await SurfaceUnderTest.StartAsync();

        using var answer = await GetAsync(surface, $"getAvatar?{SignedIn}&username=joe");

        Assert.Equal(SampleMedia.Picture, await answer.Content.ReadAsByteArrayAsync(Stop));
    }

    [Fact]
    public async Task LyricsAreFoundOrTheElementIsEmpty()
    {
        await using var surface = await SurfaceUnderTest.StartAsync();

        var found = (await surface.GetJsonAsync("getLyrics", $"{SignedIn}&title=Taxman")).GetProperty("lyrics");
        var none = (await surface.GetJsonAsync("getLyrics", SignedIn)).GetProperty("lyrics");

        Assert.Equal("One, two\nthree", found.GetProperty("value").GetString());
        Assert.Equal("The Beatles", found.GetProperty("artist").GetString());
        Assert.Equal(string.Empty, none.GetProperty("value").GetString());
        Assert.False(none.TryGetProperty("artist", out _));
    }

    [Fact]
    public async Task LyricsByIdAreMainTracksWithTimedLinesInOrder()
    {
        await using var surface = await SurfaceUnderTest.StartAsync();

        var list = (await surface.GetJsonAsync("getLyricsBySongId", $"{SignedIn}&id=so-1")).GetProperty("lyricsList");

        Assert.Equal(
            """{"structuredLyrics":[{"lang":"eng","synced":true,"line":[{"value":"Oh\u0001 né echo","start":1000},{"value":"Second","start":5000}],"displayArtist":"The Beatles","offset":-100},{"lang":"und","synced":false,"line":[{"value":"One"},{"value":"Two"}]}]}""",
            Compact(list));
    }

    [Fact]
    public async Task EnhancedLyricsMeetTheSpecsMustsWhateverTheFileSays()
    {
        await using var surface = await SurfaceUnderTest.StartAsync();

        var tracks = (await surface.GetJsonAsync("getLyricsBySongId", $"{SignedIn}&id=so-1&enhanced=true"))
            .GetProperty("lyricsList").GetProperty("structuredLyrics");
        var timed = tracks[0];

        Assert.Equal(["main", "main", "translation"], tracks.EnumerateArray().Select(track => track.GetProperty("kind").GetString()));
        // The line that ends before it starts has no end; one that ends as it starts keeps it.
        Assert.Equal(3000, timed.GetProperty("line")[0].GetProperty("end").GetInt64());
        Assert.False(timed.GetProperty("line")[1].TryGetProperty("end", out _));
        Assert.Equal(0, tracks[2].GetProperty("line")[0].GetProperty("end").GetInt64());
        Assert.False(tracks[1].TryGetProperty("cueLine", out _));
        // The unnamed voice gets a main agent and leads; the singer who sings nothing is left out.
        Assert.Equal("""[{"id":"main","role":"main"},{"id":"back","role":"bg"}]""", Compact(timed.GetProperty("agents")));
        Assert.Equal(
            """[{"index":0,"start":1000,"end":3000,"value":"Oh né","agentId":"main","cue":[{"start":1000,"end":1500,"byteStart":0,"byteEnd":1,"value":"Oh"},{"start":1500,"end":3000,"byteStart":3,"byteEnd":5,"value":"né"}]},{"index":0,"start":1000,"end":3000,"value":"echo","agentId":"back","cue":[{"start":2000,"byteStart":0,"byteEnd":3,"value":"echo"}]}]""",
            Compact(timed.GetProperty("cueLine")));
    }

    [Fact]
    public async Task WhatIsWrongWithAPartOfALyricsTrackStaysOutOfTheAnswer()
    {
        await using var surface = await SurfaceUnderTest.StartAsync();

        var tracks = (await surface.GetJsonAsync("getLyricsBySongId", $"{SignedIn}&id=so-odd&enhanced=true"))
            .GetProperty("lyricsList").GetProperty("structuredLyrics").EnumerateArray().ToList();

        // The track with no lines is gone; blank and unwritable languages are unknown.
        Assert.Equal(5, tracks.Count);
        Assert.All(tracks, track => Assert.Equal("und", track.GetProperty("lang").GetString()));
        Assert.False(tracks[0].TryGetProperty("cueLine", out _));
        Assert.Equal(
            """[{"index":0,"start":0,"value":"😀a","cue":[{"start":10,"end":10,"byteStart":4,"byteEnd":4,"value":"a"}]}]""",
            Compact(tracks[1].GetProperty("cueLine")).Replace("\\uD83D\\uDE00", "😀", StringComparison.Ordinal));
        Assert.False(tracks[1].TryGetProperty("agents", out _));
        Assert.Equal("""[{"id":"x","role":"main"},{"id":"y","role":"voice"}]""", Compact(tracks[2].GetProperty("agents")));
        Assert.Equal("""[{"id":"main","role":"main"}]""", Compact(tracks[3].GetProperty("agents")));
        Assert.Equal("""[{"id":"main_","role":"main"},{"id":"main","role":"voice"}]""", Compact(tracks[4].GetProperty("agents")));
    }

    [Fact]
    public async Task ASongWithoutLyricsAnswersAnEmptyListAndAnUnknownOneIsNotFound()
    {
        await using var surface = await SurfaceUnderTest.StartAsync();

        var none = (await surface.GetJsonAsync("getLyricsBySongId", $"{SignedIn}&id=so-gone")).GetProperty("lyricsList");
        var unknown = (await surface.GetJsonAsync("getLyricsBySongId", $"{SignedIn}&id=nope")).GetProperty("error");

        Assert.Equal("{}", Compact(none));
        Assert.Equal(70, unknown.GetProperty("code").GetInt32());
    }

    private static readonly JsonSerializerOptions Unescaped =
        new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static string Compact(JsonElement element) => JsonSerializer.Serialize(element, Unescaped);

    [Fact]
    public async Task AnHlsPlaylistLinksSegmentsThatNeedNoSignIn()
    {
        await using var surface = await SurfaceUnderTest.StartAsync();

        var playlist = await surface.GetAsync($"/rest/hls.m3u8?{SignedIn}&id=so-1&bitRate=96");
        var links = Links(playlist);
        using var last = await GetAsync(surface, links[^1]);
        var bytes = await last.Content.ReadAsByteArrayAsync(Stop);

        Assert.Equal(3, links.Count);
        Assert.Contains("#EXTINF:5.000,", playlist, StringComparison.Ordinal);
        Assert.EndsWith("#EXT-X-ENDLIST\n", playlist, StringComparison.Ordinal);
        Assert.DoesNotContain(SurfaceUnderTest.Password, playlist, StringComparison.Ordinal);
        Assert.Equal("video/mp2t", last.Content.Headers.ContentType?.MediaType);
        Assert.Equal(0x47, bytes[0]); // What every transport stream packet starts with.
    }

    [Fact]
    public async Task ASegmentPastTheEndOfTheAudioIsEmptyNotAFailure()
    {
        await using var surface = await SurfaceUnderTest.StartAsync();

        var links = Links(await surface.GetAsync($"/rest/hls.m3u8?{SignedIn}&id=so-overlong&bitRate=96"));
        using var last = await GetAsync(surface, links[^1]);

        Assert.Equal(5, links.Count);
        Assert.Equal(HttpStatusCode.OK, last.StatusCode);
        Assert.Equal("video/mp2t", last.Content.Headers.ContentType?.MediaType);
        Assert.Empty(await last.Content.ReadAsByteArrayAsync(Stop));
    }

    [Fact]
    public async Task SeveralBitratesGiveAPlaylistOfPlaylists()
    {
        await using var surface = await SurfaceUnderTest.StartAsync();

        var playlist = await surface.GetAsync($"/rest/hls.m3u8?{SignedIn}&id=so-1&bitRate=64&bitRate=192@480x360");
        var variants = Links(playlist);
        var first = await surface.GetAsync($"/rest/{variants[0]}");

        Assert.Contains("BANDWIDTH=64000", playlist, StringComparison.Ordinal);
        Assert.Contains("BANDWIDTH=192000", playlist, StringComparison.Ordinal);
        Assert.Equal(2, variants.Count);
        Assert.Equal(3, Links(first).Count);
    }

    [Theory]
    [InlineData("segment=0", "segment=1")]
    [InlineData("bitRate=96", "bitRate=320")]
    [InlineData("id=so-1", "id=so-gone")]
    [InlineData("expires=", "expires=9")]
    [InlineData("signature=", "signature=0")]
    [InlineData("signature=", "unsigned=")]
    [InlineData("expires=", "never=")]
    [InlineData("id=so-1", "other=so-1")]
    public async Task AChangedLinkIsRefused(string part, string changed)
    {
        await using var surface = await SurfaceUnderTest.StartAsync();
        var link = Links(await surface.GetAsync($"/rest/hls.m3u8?{SignedIn}&id=so-1&bitRate=96"))[0];

        var answer = await surface.GetAsync($"/rest/{link.Replace(part, changed, StringComparison.Ordinal)}&f=json");

        Assert.Equal(50, Code(answer));
    }

    [Fact]
    public async Task ALinkExpires()
    {
        var listening = new SampleListening();
        await using var surface = await SurfaceUnderTest.StartAsync(listening: listening);
        var link = Links(await surface.GetAsync($"/rest/hls.m3u8?{SignedIn}&id=so-1"))[0];
        listening.Elapsed = TimeSpan.FromHours(11);
        using var inTime = await GetAsync(surface, link);
        listening.Elapsed = TimeSpan.FromHours(13);

        var answer = await surface.GetAsync($"/rest/{link}&f=json");
        Assert.Equal("video/mp2t", inTime.Content.Headers.ContentType?.MediaType);

        Assert.Equal(50, Code(answer));
    }

    [Fact]
    public async Task AVariantLinkDoesNotExtendTheAccessItCameWith()
    {
        var listening = new SampleListening();
        await using var surface = await SurfaceUnderTest.StartAsync(listening: listening);
        var variant = Links(await surface.GetAsync($"/rest/hls.m3u8?{SignedIn}&id=so-1&bitRate=64&bitRate=128"))[0];
        listening.Elapsed = TimeSpan.FromHours(11);
        var segment = Links(await surface.GetAsync($"/rest/{variant}"))[0];
        listening.Elapsed = TimeSpan.FromHours(13);

        var answer = await surface.GetAsync($"/rest/{segment}&f=json");

        Assert.Equal(50, Code(answer));
    }

    [Fact]
    public async Task OnlySoManyTranscodeAtOnce()
    {
        using var transcoder = new FfmpegTranscoder("ffmpeg", maximumAtOnce: 1);
        await using var surface = await SurfaceUnderTest.StartAsync(transcoder: transcoder);
        var request = new TranscodeRequest(await SongPathAsync(), TranscodeFormat.Mp3, 128);

        await using (await transcoder.OpenAsync(request, Stop))
        {
            var refused = await surface.GetJsonAsync("stream", $"{SignedIn}&id=so-1&format=mp3");
            Assert.Equal(0, refused.GetProperty("error").GetProperty("code").GetInt32());
        }

        await using var again = await transcoder.OpenAsync(request, Stop);
        Assert.True(again.CanRead);
    }

    [Theory]
    [InlineData("ffmpeg", "/no such file")]
    [InlineData("no-such-ffmpeg", "/no such file")]
    public async Task WhatCannotBeTranscodedFailsBeforeAnythingIsSent(string ffmpeg, string source)
    {
        using var transcoder = new FfmpegTranscoder(ffmpeg, maximumAtOnce: 1);
        var request = new TranscodeRequest(source, TranscodeFormat.Mp3, 128);

        // Twice, as a failure must not use up the one place.
        await Assert.ThrowsAsync<TranscodeException>(() => transcoder.OpenAsync(request, Stop));
        await Assert.ThrowsAsync<TranscodeException>(() => transcoder.OpenAsync(request, Stop));
    }

    [Theory]
    [InlineData("stream")]
    [InlineData("download")]
    public async Task AFileThatCannotBeReadIsRefusedWhole(string method)
    {
        await using var surface = await SurfaceUnderTest.StartAsync();
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/rest/{method}?{SignedIn}&id=so-locked");
        request.Headers.Range = new RangeHeaderValue(0, 5);

        using var answer = await surface.Client.SendAsync(request, Stop);

        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
        Assert.Null(answer.Content.Headers.ContentRange);
        Assert.Equal("text/xml", answer.Content.Headers.ContentType?.MediaType);
        Assert.Contains("code=\"0\"", await answer.Content.ReadAsStringAsync(Stop), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AMonoSongStaysMono()
    {
        using var transcoder = new FfmpegTranscoder("ffmpeg", maximumAtOnce: 1);
        var request = new TranscodeRequest(await SongPathAsync(), TranscodeFormat.Mp3, 128);
        await using var audio = await transcoder.OpenAsync(request, Stop);
        using var bytes = new MemoryStream();
        await audio.CopyToAsync(bytes, Stop);

        var path = Path.Combine(AppContext.BaseDirectory, "mono.mp3");

        Assert.Equal("1", await ChannelsAsync(bytes.ToArray(), path));
    }

    [Theory]
    [InlineData("5.1(side)")]
    [InlineData("quad(side)")]
    public async Task SurroundIsTranscodedWithinTheBitrate(string layout)
    {
        const int Seconds = 10;
        var source = Path.Combine(AppContext.BaseDirectory, $"surround {layout.Replace('(', '-')}.wav");
        using (var make = System.Diagnostics.Process.Start(
            "ffmpeg",
            ["-v", "error", "-nostdin", "-y", "-f", "lavfi", "-i", $"anoisesrc=d={Seconds},aformat=channel_layouts={layout}", source]))
        {
            await make.WaitForExitAsync(Stop);
        }

        using var transcoder = new FfmpegTranscoder("ffmpeg", maximumAtOnce: 1);
        foreach (var format in new[] { TranscodeFormat.Opus, TranscodeFormat.Aac })
        {
            await using var audio = await transcoder.OpenAsync(new TranscodeRequest(source, format, 48), Stop);
            using var bytes = new MemoryStream();
            await audio.CopyToAsync(bytes, Stop);

            Assert.InRange(bytes.Length * 8 / Seconds / 1000, 1, 60);
            Assert.Equal("2", await ChannelsAsync(bytes.ToArray(), $"{source}.{format.Suffix}"));
        }
    }

    [Fact]
    public async Task AnHlsSegmentHoldsItsTenSecondsOnly()
    {
        await using var surface = await SurfaceUnderTest.StartAsync();
        var links = Links(await surface.GetAsync($"/rest/hls.m3u8?{SignedIn}&id=so-1&bitRate=9000"));

        using var first = await GetAsync(surface, links[0]);
        var bytes = await first.Content.ReadAsByteArrayAsync(Stop);

        // Ten of the song's 25 seconds, at 320 kbps at most, and a transport stream's overhead.
        Assert.InRange(bytes.Length, 100_000, 600_000);
        Assert.Contains("bitRate=320&", links[0], StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(64)]
    [InlineData(192)]
    public async Task AnHlsSegmentStaysNearTheBitrateAskedOfIt(int kbps)
    {
        const int Seconds = 10;
        var source = Path.Combine(AppContext.BaseDirectory, $"noise for {kbps}.wav");
        using (var make = System.Diagnostics.Process.Start(
            "ffmpeg",
            ["-v", "error", "-nostdin", "-y", "-f", "lavfi", "-i", "anoisesrc=d=30:a=0.5,aformat=channel_layouts=stereo:sample_rates=44100", source]))
        {
            await make.WaitForExitAsync(Stop);
        }

        using var transcoder = new FfmpegTranscoder("ffmpeg", maximumAtOnce: 1);
        var request = new TranscodeRequest(source, TranscodeFormat.HlsSegment, kbps)
        {
            Start = TimeSpan.FromSeconds(Seconds),
            Length = TimeSpan.FromSeconds(Seconds),
            KeepsPlaceInSong = true,
        };
        await using var audio = await transcoder.OpenAsync(request, Stop);
        using var bytes = new MemoryStream();
        await audio.CopyToAsync(bytes, Stop);

        // The transport stream's own repeated tables used to add a fifth.
        Assert.InRange(bytes.Length * 8 / Seconds / 1000.0, kbps * 0.9, kbps * 1.1);
    }

    [Fact]
    public async Task OnlyAnHlsPartKeepsItsPlaceInTheSong()
    {
        await using var surface = await SurfaceUnderTest.StartAsync();
        var links = Links(await surface.GetAsync($"/rest/hls.m3u8?{SignedIn}&id=so-1"));

        using var segment = await GetAsync(surface, links[1]);
        using var stream = await GetAsync(surface, $"stream?{SignedIn}&id=so-1&format=opus&timeOffset=10");

        Assert.InRange(await StartSecondsAsync(await segment.Content.ReadAsByteArrayAsync(Stop), "second.ts"), 9, 13);
        Assert.InRange(await StartSecondsAsync(await stream.Content.ReadAsByteArrayAsync(Stop), "later.opus"), -1, 1);
    }

    private static async Task<double> StartSecondsAsync(byte[] audio, string name) => double.Parse(
        await ProbeAsync(audio, Path.Combine(AppContext.BaseDirectory, name), "format=start_time"),
        System.Globalization.CultureInfo.InvariantCulture);

    private static Task<string> ChannelsAsync(byte[] audio, string path) =>
        ProbeAsync(audio, path, "stream=channels");

    private static async Task<string> ProbeAsync(byte[] audio, string path, string entry)
    {
        await File.WriteAllBytesAsync(path, audio, Stop);
        var start = new System.Diagnostics.ProcessStartInfo(
            "ffprobe",
            ["-v", "error", "-show_entries", entry, "-of", "csv=p=0", path])
        {
            RedirectStandardOutput = true,
        };
        using var probe = System.Diagnostics.Process.Start(start)!;
        return (await probe.StandardOutput.ReadToEndAsync(Stop)).Trim();
    }

    private static async Task<string> SongPathAsync() =>
        (await new SampleMedia().FindSongFileAsync("so-1", MusicScope.Everything, Stop))!.FullPath;

    private static Task<HttpResponseMessage> GetAsync(SurfaceUnderTest surface, string path) =>
        surface.Client.GetAsync($"/rest/{path}", Stop);

    private static List<string> Links(string playlist) =>
        playlist.Split('\n').Where(line => line.Length > 0 && !line.StartsWith('#')).ToList();

    private static int Code(string json) => JsonDocument.Parse(json).RootElement
        .GetProperty("subsonic-response").GetProperty("error").GetProperty("code").GetInt32();
}
