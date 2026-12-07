using Fonoteca.Listening.Accounts;
using Fonoteca.OpenSubsonic.Authentication;
using static Fonoteca.OpenSubsonic.Tests.SurfaceUnderTest;

namespace Fonoteca.OpenSubsonic.Tests;

public class AuthenticationTests
{
    [Theory]
    [InlineData($"apiKey={ApiKey}")]
    [InlineData($"u={Username}&p={Password}")]
    [InlineData($"u={Username}&p=enc:736573616d65")]
    // The spec's own example: md5("sesame" + "c19b2d").
    [InlineData($"u={Username}&s=c19b2d&t=26719a1196d2a940705a59634eb18eab")]
    public async Task Each_way_of_signing_in_is_accepted(string credentials)
    {
        await using var surface = await StartAsync();

        var response = await surface.GetJsonAsync("ping", $"{credentials}&{Common}");

        Assert.Equal("ok", response.GetProperty("status").GetString());
    }

    [Theory]
    [InlineData($"u={Username}&p=wrong&{Common}", 40)]
    [InlineData($"u=nobody&p={Password}&{Common}", 40)]
    [InlineData($"u={Username}&s=c19b2d&t=00000000000000000000000000000000&{Common}", 40)]
    [InlineData($"apiKey=wrong&{Common}", 44)]
    [InlineData($"APIKEY={ApiKey}&{Common}", 10)]
    [InlineData($"U={Username}&P={Password}&{Common}", 10)]
    [InlineData($"u={Username}&s=c19b2d&t=26719A1196D2A940705A59634EB18EAB&{Common}", 40)]
    [InlineData($"apiKey=&{Common}", 44)]
    [InlineData($"apiKey={ApiKey}&u={Username}&{Common}", 43)]
    [InlineData($"apiKey={ApiKey}&p={Password}&{Common}", 43)]
    [InlineData($"u={Username}&p={Password}&t=x&s=y&{Common}", 43)]
    [InlineData($"u={Username}&p={Password}&s=y&{Common}", 43)]
    [InlineData($"apiKey={ApiKey}&t=x&{Common}", 43)]
    [InlineData($"apiKey={ApiKey}&s=y&{Common}", 43)]
    [InlineData($"{Common}", 10)]
    [InlineData($"u={Username}&{Common}", 10)]
    [InlineData($"u={Username}&t=x&{Common}", 10)]
    [InlineData($"u={Username}&p={Password}&c=tests", 10)]
    [InlineData($"u={Username}&p={Password}&v=1.16.1", 10)]
    [InlineData($"u={Username}&p={Password}&c=tests&v=0.9.0", 20)]
    [InlineData($"u={Username}&p={Password}&c=tests&v=1.17.0", 30)]
    [InlineData($"u={Username}&p={Password}&c=tests&v=2.0.0", 30)]
    [InlineData($"u={Username}&p={Password}&c=tests&v=latest", 0)]
    public async Task A_refusal_names_its_reason(string query, int code)
    {
        await using var surface = await StartAsync();

        var response = await surface.GetJsonAsync("ping", query);

        Assert.Equal("failed", response.GetProperty("status").GetString());
        Assert.Equal(code, response.GetProperty("error").GetProperty("code").GetInt32());
    }

    [Theory]
    [InlineData("1.0.0")]
    [InlineData("1.16.9")]
    [InlineData("1.14")]
    public async Task An_older_or_equal_client_is_served(string version)
    {
        await using var surface = await StartAsync();

        var response = await surface.GetJsonAsync("ping", $"u={Username}&p={Password}&c=tests&v={version}");

        Assert.Equal("ok", response.GetProperty("status").GetString());
    }

    [Fact]
    public async Task Repeated_failures_lock_out_even_the_right_password()
    {
        await using var surface = await StartAsync();
        for (var attempt = 0; attempt < SignInLimiter.MaximumFailures; attempt++)
        {
            await surface.GetJsonAsync("ping", $"u={Username.ToUpperInvariant()}&p=wrong&{Common}");
        }

        var locked = await surface.GetJsonAsync("ping", SignedIn);
        var byKey = await surface.GetJsonAsync("ping", $"apiKey={ApiKey}&{Common}");

        Assert.Equal(40, locked.GetProperty("error").GetProperty("code").GetInt32());
        Assert.Equal("ok", byKey.GetProperty("status").GetString());
    }

    [Fact]
    public async Task Successful_sign_ins_never_count_against_the_limit()
    {
        await using var surface = await StartAsync();

        var responses = await Task.WhenAll(
            Enumerable.Range(0, 50).Select(_ => surface.GetJsonAsync("ping", SignedIn)));

        Assert.All(responses, response => Assert.Equal("ok", response.GetProperty("status").GetString()));
    }
}
