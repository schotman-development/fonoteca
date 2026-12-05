using System.Text;
using System.Xml.Linq;
using Fonoteca.Listening.Accounts;
using static Fonoteca.OpenSubsonic.Tests.SurfaceUnderTest;

namespace Fonoteca.OpenSubsonic.Tests;

public class ProtocolTests
{
    private static readonly XNamespace Subsonic = "http://subsonic.org/restapi";

    [Theory]
    [InlineData("/rest/ping")]
    [InlineData("/rest/ping.view")]
    public async Task Xml_is_the_default_and_carries_the_envelope(string path)
    {
        await using var surface = await StartAsync();

        var root = XDocument.Parse(await surface.GetAsync($"{path}?{SignedIn}")).Root!;

        Assert.Equal(Subsonic + "subsonic-response", root.Name);
        Assert.Equal("ok", root.Attribute("status")!.Value);
        Assert.Equal("1.16.1", root.Attribute("version")!.Value);
        Assert.Equal("fonoteca", root.Attribute("type")!.Value);
        Assert.NotEmpty(root.Attribute("serverVersion")!.Value);
        Assert.Equal("true", root.Attribute("openSubsonic")!.Value);
        Assert.Empty(root.Elements());
    }

    [Fact]
    public async Task An_error_is_an_element_with_attributes()
    {
        await using var surface = await StartAsync();

        var root = XDocument.Parse(await surface.GetAsync($"/rest/ping?u={Username}&p=no&{Common}")).Root!;
        var error = root.Element(Subsonic + "error")!;

        Assert.Equal("failed", root.Attribute("status")!.Value);
        Assert.Equal("40", error.Attribute("code")!.Value);
        Assert.NotEmpty(error.Attribute("message")!.Value);
    }

    [Fact]
    public async Task A_form_post_carries_the_arguments()
    {
        await using var surface = await StartAsync();
        var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["u"] = Username,
            ["p"] = Password,
            ["v"] = "1.16.1",
            ["c"] = "tests",
            ["f"] = "json",
        });

        var response = await surface.Client.PostAsync("/rest/ping", form, TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal("application/json", response.Content.Headers.ContentType!.MediaType);
        Assert.Contains("\"status\":\"ok\"", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_form_post_may_repeat_a_value_beyond_the_framework_default()
    {
        await using var surface = await StartAsync();
        var fields = Enumerable.Range(0, 5000).Select(number => KeyValuePair.Create("songId", $"{number}"));
        var form = new FormUrlEncodedContent(fields);

        var response = await surface.Client.PostAsync(
            $"/rest/ping?{SignedIn}", form, TestContext.Current.CancellationToken);

        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("status=\"ok\"", body, StringComparison.Ordinal);
    }

    private const int FormLimit = 10 * 1024 * 1024;

    [Theory]
    [InlineData("&a=%00", 0, false, "ok")]
    [InlineData("&a=", 5 * 1024 * 1024, false, "ok")]
    [InlineData("&a=", FormLimit, false, "ok")]
    [InlineData("&a=", FormLimit + 1, false, "failed")]
    [InlineData("&a=", FormLimit + 1, true, "failed")]
    public async Task A_form_body_is_read_up_to_its_limit(string tail, int bytes, bool chunked, string status)
    {
        await using var surface = await StartAsync();
        var body = SignedIn + tail;
        body += new string('x', Math.Max(0, bytes - body.Length));
        var content = new StringContent(body, null, "application/x-www-form-urlencoded");
        var request = new HttpRequestMessage(HttpMethod.Post, "/rest/ping?f=json") { Content = content };
        if (chunked)
        {
            request.Headers.TransferEncodingChunked = true;
            request.Content = new StreamContent(new UnknownLength(Encoding.UTF8.GetBytes(body)));
            request.Content.Headers.ContentType = content.Headers.ContentType;
        }

        var response = await surface.Client.SendAsync(request, TestContext.Current.CancellationToken);
        var answer = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Contains($"\"status\":\"{status}\"", answer, StringComparison.Ordinal);
        Assert.DoesNotContain("Internal server error", answer, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Jsonp_wraps_the_answer_in_the_callback()
    {
        await using var surface = await StartAsync();

        var body = await surface.GetAsync($"/rest/ping?{SignedIn}&f=jsonp&callback=done_$1");

        Assert.StartsWith("done_$1({\"subsonic-response\":", body, StringComparison.Ordinal);
        Assert.EndsWith(");", body, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("", 10)]
    [InlineData("&callback=alert(1)//", 0)]
    [InlineData("&callback=done%0A", 0)]
    [InlineData("&callback=app.done", 0)]
    [InlineData("&callback=a.", 0)]
    public async Task Jsonp_without_a_usable_callback_is_refused_in_plain_json(string callback, int code)
    {
        await using var surface = await StartAsync();

        var body = await surface.GetAsync($"/rest/ping?{SignedIn}&f=jsonp{callback}");

        Assert.StartsWith("{\"subsonic-response\":", body, StringComparison.Ordinal);
        Assert.Contains($"\"code\":{code}", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_license_is_valid_in_both_encodings()
    {
        await using var surface = await StartAsync();

        var json = await surface.GetJsonAsync("getLicense", SignedIn);
        var xml = XDocument.Parse(await surface.GetAsync($"/rest/getLicense?{SignedIn}")).Root!;

        Assert.True(json.GetProperty("license").GetProperty("valid").GetBoolean());
        Assert.Equal("true", xml.Element(Subsonic + "license")!.Attribute("valid")!.Value);
    }

    [Fact]
    public async Task Token_info_names_the_account()
    {
        await using var surface = await StartAsync();

        var response = await surface.GetJsonAsync("tokenInfo", $"apiKey={ApiKey}&{Common}");

        Assert.Equal(Username, response.GetProperty("tokenInfo").GetProperty("username").GetString());
    }

    [Fact]
    public async Task Extensions_are_listed_without_signing_in()
    {
        await using var surface = await StartAsync();

        var json = await surface.GetJsonAsync("getOpenSubsonicExtensions", "");
        var xml = XDocument.Parse(await surface.GetAsync("/rest/getOpenSubsonicExtensions")).Root!;

        var names = json.GetProperty("openSubsonicExtensions").EnumerateArray()
            .Select(extension => extension.GetProperty("name").GetString());
        Assert.Equal(["apiKeyAuthentication", "formPost", "indexBasedQueue", "playbackReport", "songLyrics", "sonicSimilarity", "topSongsByArtistId", "transcodeOffset", "transcoding"], names);
        var lyrics = json.GetProperty("openSubsonicExtensions").EnumerateArray()
            .Single(extension => extension.GetProperty("name").GetString() == "songLyrics");
        Assert.Equal([1, 2], lyrics.GetProperty("versions").EnumerateArray().Select(version => version.GetInt32()));
        var playback = json.GetProperty("openSubsonicExtensions").EnumerateArray()
            .Single(extension => extension.GetProperty("name").GetString() == "playbackReport");
        Assert.Equal([1], playback.GetProperty("versions").EnumerateArray().Select(version => version.GetInt32()));

        var first = xml.Elements(Subsonic + "openSubsonicExtensions").First();
        Assert.Equal("apiKeyAuthentication", first.Attribute("name")!.Value);
        Assert.Equal("1", first.Element(Subsonic + "versions")!.Value);
    }

    [Fact]
    public async Task An_unexpected_failure_is_a_generic_error_that_says_nothing_about_it()
    {
        await using var surface = await StartAsync(new BrokenAccounts());

        var response = await surface.GetJsonAsync("ping", SignedIn);

        var error = response.GetProperty("error");
        Assert.Equal(0, error.GetProperty("code").GetInt32());
        Assert.Equal("Internal server error.", error.GetProperty("message").GetString());
    }

    private sealed class UnknownLength(byte[] bytes) : MemoryStream(bytes)
    {
        public override bool CanSeek => false;
    }

    private sealed class BrokenAccounts : IAccountAuthentication
    {
        public Task<Account?> FindByApiKeyAsync(string apiKey, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("secret detail");

        public Task<Account?> VerifyPasswordAsync(string username, string password, CancellationToken token) =>
            throw new InvalidOperationException("secret detail");

        public Task<Account?> VerifyTokenAsync(string username, string token, string salt, CancellationToken stop) =>
            throw new InvalidOperationException("secret detail");
    }
}
