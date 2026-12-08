using System.Net;
using System.Text;
using System.Text.Json;
using Fonoteca.Library.Transcoding;

namespace Fonoteca.OpenSubsonic.Tests;

/// <summary>What a client is told when the transcoder is full and when something unforeseen breaks.</summary>
public sealed class FailureTests
{
    private const string SignedIn = SurfaceUnderTest.SignedIn;
    private const string Song = "mediaId=so-1&mediaType=song";
    private const string NeedsFlac = """{"transcodingProfiles":[{"audioCodec":"flac"}]}""";
    private const string InternalError = "Internal server error.";

    private static CancellationToken Stop => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AFullTranscoderIsA503WithItsReasonOnTheTranscodeStream()
    {
        await using var surface = await SurfaceUnderTest.StartAsync(transcoder: new BrokenTranscoder(new TranscoderBusyException()));

        using var answer = await StreamTranscodeAsync(surface);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, answer.StatusCode);
        Assert.Equal("Too many transcodes are running.", await answer.Content.ReadAsStringAsync(Stop));
    }

    [Fact]
    public async Task AFullTranscoderIsAnErrorEnvelopeOnStream()
    {
        await using var surface = await SurfaceUnderTest.StartAsync(transcoder: new BrokenTranscoder(new TranscoderBusyException()));

        var response = await surface.GetJsonAsync("stream", $"{SignedIn}&id=so-1&format=mp3");

        Assert.Equal("failed", response.GetProperty("status").GetString());
        Assert.Equal(0, response.GetProperty("error").GetProperty("code").GetInt32());
        Assert.Equal("Too many transcodes are running.", response.GetProperty("error").GetProperty("message").GetString());
    }

    [Fact]
    public async Task AnUnforeseenFailureIsAnEnvelopeThatLeaksNothing()
    {
        await using var surface = await SurfaceUnderTest.StartAsync(transcoder: new BrokenTranscoder(new InvalidOperationException("secret /srv/music path")));

        var body = await surface.GetAsync($"/rest/stream?{SignedIn}&id=so-1&format=mp3&f=json");

        var response = JsonDocument.Parse(body).RootElement.GetProperty("subsonic-response");
        Assert.Equal("failed", response.GetProperty("status").GetString());
        Assert.Equal(InternalError, response.GetProperty("error").GetProperty("message").GetString());
        Assert.DoesNotContain("secret", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnUnforeseenFailureOnTheTranscodeStreamIsA500WithPlainText()
    {
        await using var surface = await SurfaceUnderTest.StartAsync(transcoder: new BrokenTranscoder(new InvalidOperationException("secret")));

        using var answer = await StreamTranscodeAsync(surface);

        Assert.Equal(HttpStatusCode.InternalServerError, answer.StatusCode);
        Assert.Equal("text/plain", answer.Content.Headers.ContentType?.MediaType);
        Assert.Equal(InternalError, await answer.Content.ReadAsStringAsync(Stop));
    }

    private static async Task<HttpResponseMessage> StreamTranscodeAsync(SurfaceUnderTest surface)
    {
        using var content = new StringContent(NeedsFlac, Encoding.UTF8, "application/json");
        using var decided = await surface.Client.PostAsync($"/rest/getTranscodeDecision?{SignedIn}&{Song}&f=json", content, Stop);
        var word = JsonDocument.Parse(await decided.Content.ReadAsStringAsync(Stop)).RootElement
            .GetProperty("subsonic-response").GetProperty("transcodeDecision").GetProperty("transcodeParams").GetString();
        return await surface.Client.GetAsync($"/rest/getTranscodeStream?{SignedIn}&{Song}&transcodeParams={word}", Stop);
    }

    private sealed class BrokenTranscoder(Exception failure) : ITranscoder
    {
        public Task<Stream> OpenAsync(TranscodeRequest request, CancellationToken cancellationToken) => Task.FromException<Stream>(failure);
    }
}
