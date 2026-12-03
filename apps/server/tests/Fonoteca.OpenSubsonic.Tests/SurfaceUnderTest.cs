using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Fonoteca.Library.Browsing;
using Fonoteca.Library.Lists;
using Fonoteca.Library.Retrieval;
using Fonoteca.Library.Search;
using Fonoteca.Library.Transcoding;
using Fonoteca.Listening.Accounts;
using Fonoteca.Listening.Hearts;
using Fonoteca.Listening.Playlists;
using Fonoteca.Listening.Plays;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Fonoteca.OpenSubsonic.Tests;

/// <summary>The surface on an in-memory server, with one account whose secrets the tests know
/// and a small library.</summary>
internal sealed class SurfaceUnderTest : IAsyncDisposable
{
    public const string Username = "joe";
    public const string Password = "sesame";
    public const string ApiKey = "43504ab81e2bfae1";
    public const string Common = "v=1.16.1&c=tests";
    public const string SignedIn = $"u={Username}&p={Password}&{Common}";
    public const string Other = "ann";
    public const string Admin = "boss";

    private readonly WebApplication _app;

    private SurfaceUnderTest(WebApplication app, HttpClient client)
    {
        _app = app;
        Client = client;
    }

    public HttpClient Client { get; }

    public static async Task<SurfaceUnderTest> StartAsync(
        IAccountAuthentication? accounts = null,
        SampleLibrary? library = null,
        SampleListening? listening = null,
        SamplePlaylists? playlists = null,
        SampleMedia? media = null,
        ITranscoder? transcoder = null)
    {
        library ??= new SampleLibrary();
        listening ??= new SampleListening();
        media ??= new SampleMedia();
        transcoder ??= new FfmpegTranscoder("ffmpeg", maximumAtOnce: 4);
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();
        builder.Services.AddSingleton(accounts ?? new OneAccount());
        builder.Services.AddSingleton<ILibraryFolders>(library);
        builder.Services.AddSingleton<ILibraryCatalogue>(library);
        builder.Services.AddSingleton<ILibraryLists>(library);
        builder.Services.AddSingleton<ILibrarySearch>(library);
        builder.Services.AddSingleton<IHearts>(listening);
        builder.Services.AddSingleton<IRatings>(listening);
        builder.Services.AddSingleton<IPlayHistory>(listening);
        builder.Services.AddSingleton<TimeProvider>(listening);
        builder.Services.AddSingleton<IPlaylists>(playlists ?? new SamplePlaylists());
        builder.Services.AddSingleton<IMediaFiles>(media);
        builder.Services.AddSingleton<IAvatars>(media);
        builder.Services.AddSingleton(transcoder);
        builder.Services.AddOpenSubsonic();
        var app = builder.Build();
        app.MapOpenSubsonic();
        await app.StartAsync();
        return new SurfaceUnderTest(app, app.GetTestClient());
    }

    public Task<string> GetAsync(string pathAndQuery) =>
        Client.GetStringAsync(pathAndQuery, TestContext.Current.CancellationToken);

    /// <summary>The <c>subsonic-response</c> object of a JSON answer.</summary>
    public async Task<JsonElement> GetJsonAsync(string method, string query)
    {
        var body = await GetAsync($"/rest/{method}?{query}&f=json");
        return JsonDocument.Parse(body).RootElement.GetProperty("subsonic-response");
    }

    public ValueTask DisposeAsync() => _app.DisposeAsync();

    private sealed class OneAccount : IAccountAuthentication
    {
        public Task<Account?> FindByApiKeyAsync(string apiKey, CancellationToken cancellationToken) =>
            Answer(Username, apiKey == ApiKey);

        public Task<Account?> VerifyPasswordAsync(string username, string password, CancellationToken token) =>
            Answer(username, password == Password);

        public Task<Account?> VerifyTokenAsync(string username, string token, string salt, CancellationToken stop)
        {
#pragma warning disable CA5351 // The protocol defines the token as an MD5.
            var expected = Convert.ToHexStringLower(MD5.HashData(Encoding.UTF8.GetBytes(Password + salt)));
#pragma warning restore CA5351
            return Answer(username, token == expected);
        }

        private static Task<Account?> Answer(string username, bool isSecretRight) => Task.FromResult(
            isSecretRight && username is Username or Other or Admin
                ? new Account(username, IsAdmin: username == Admin)
                : null);
    }
}
