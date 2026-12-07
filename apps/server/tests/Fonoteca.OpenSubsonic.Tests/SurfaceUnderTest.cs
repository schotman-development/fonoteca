using System.Text.Json;
using Fonoteca.Library.Browsing;
using Fonoteca.Library.Insights;
using Fonoteca.Library.Lists;
using Fonoteca.Library.Radio;
using Fonoteca.Library.Retrieval;
using Fonoteca.Library.Scan;
using Fonoteca.Library.Search;
using Fonoteca.Library.Similarity;
using Fonoteca.Library.Transcoding;
using Fonoteca.Listening.Accounts;
using Fonoteca.Listening.Hearts;
using Fonoteca.Listening.Playlists;
using Fonoteca.Listening.PlayQueues;
using Fonoteca.Listening.Plays;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Fonoteca.OpenSubsonic.Tests;

/// <summary>The surface on an in-memory server, with accounts whose secrets the tests know and a
/// small library.</summary>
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
        ITranscoder? transcoder = null,
        SampleAccounts? users = null,
        SampleScan? scan = null,
        SampleRadio? radio = null,
        SampleInsights? insights = null,
        SampleSonic? sonic = null)
    {
        users ??= new SampleAccounts();
        library ??= new SampleLibrary();
        listening ??= new SampleListening();
        media ??= new SampleMedia();
        transcoder ??= new FfmpegTranscoder("ffmpeg", maximumAtOnce: 4);
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();
        builder.Services.AddSingleton(accounts ?? users);
        builder.Services.AddSingleton<IAccounts>(users);
        builder.Services.AddSingleton<ILibraryFolders>(library);
        builder.Services.AddSingleton<ILibraryCatalogue>(library);
        builder.Services.AddSingleton<ILibraryLists>(library);
        builder.Services.AddSingleton<ILibrarySearch>(library);
        builder.Services.AddSingleton<ILibraryInsights>(insights ?? new SampleInsights());
        builder.Services.AddSingleton<ISonicSimilarity>(sonic ?? new SampleSonic());
        builder.Services.AddSingleton<IHearts>(listening);
        builder.Services.AddSingleton<IRatings>(listening);
        builder.Services.AddSingleton<IPlayHistory>(listening);
        builder.Services.AddSingleton<IPlayQueues>(listening);
        builder.Services.AddSingleton<TimeProvider>(listening);
        builder.Services.AddSingleton<IPlaylists>(playlists ?? new SamplePlaylists());
        builder.Services.AddSingleton<IMediaFiles>(media);
        builder.Services.AddSingleton<IAvatars>(media);
        builder.Services.AddSingleton(transcoder);
        builder.Services.AddSingleton<ILibraryScan>(scan ?? new SampleScan());
        builder.Services.AddSingleton<IRadioStations>(radio ?? new SampleRadio());
        builder.Services.AddSingleton<SignInLimiter>();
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
}
