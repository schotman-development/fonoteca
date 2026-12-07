using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Fonoteca.Library.Browsing;
using Fonoteca.Library.Retrieval;
using Fonoteca.Library.Scan;
using Fonoteca.Listening;
using Fonoteca.Listening.Accounts;
using Fonoteca.Listening.ListenBrainz;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Testcontainers.PostgreSql;

[assembly: AssemblyFixture(typeof(Fonoteca.WebApi.Tests.Postgres))]

namespace Fonoteca.WebApi.Tests;

/// <summary>A PostgreSQL for the whole run; each test takes a database of its own in it.</summary>
public sealed class Postgres : IAsyncLifetime
{
    // A static constructor runs before the builder below asks for a container runtime.
    static Postgres()
    {
        var socket = Path.Combine(Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR") ?? "", "podman/podman.sock");
        if (Environment.GetEnvironmentVariable("DOCKER_HOST") is null && File.Exists(socket))
        {
            Environment.SetEnvironmentVariable("DOCKER_HOST", $"unix://{socket}");
            Environment.SetEnvironmentVariable("TESTCONTAINERS_RYUK_DISABLED", "true");
        }
    }

    private readonly PostgreSqlContainer _container =
        new PostgreSqlBuilder("docker.io/library/postgres:18-alpine").Build();

    public string NewDatabase() =>
        new Npgsql.NpgsqlConnectionStringBuilder(_container.GetConnectionString())
        {
            Database = "test_" + Guid.NewGuid().ToString("N"),
        }.ConnectionString;

    public async ValueTask InitializeAsync() => await _container.StartAsync();

    public async ValueTask DisposeAsync() => await _container.DisposeAsync();
}

/// <summary>The API on an in-memory server over the real Listening module and a database of its own.</summary>
internal sealed class WebApiUnderTest : IAsyncDisposable
{
    public const string Password = "sesame";

    public static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 1, 2, 3];

    private readonly WebApplication _app;

    private WebApiUnderTest(WebApplication app)
    {
        _app = app;
        Server = app.GetTestServer();
    }

    public TestServer Server { get; }

    public FakeScan Scan { get; private init; } = null!;

    public static async Task<WebApiUnderTest> StartAsync(Postgres postgres)
    {
        var scan = new FakeScan();
        var listenBrainz = new FakeListenBrainz();
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();
        builder.Services.AddListening(new ListeningOptions { PasswordKey = Convert.ToBase64String(new byte[32]) }, postgres.NewDatabase());
        builder.Services.AddSingleton(scan);
        builder.Services.AddSingleton<ILibraryScan>(scan);
        builder.Services.AddSingleton<ILibraryFolders, FakeFolders>();
        builder.Services.AddSingleton<IPictureScaler, FakeScaler>();
        builder.Services.AddSingleton(listenBrainz);
        builder.Services.AddSingleton<IListenBrainzLinks>(listenBrainz);
        builder.Services.AddSingleton<IListenBrainzImport>(listenBrainz);
        var app = builder.Build();
        await app.Services.MigrateListeningAsync(TestContext.Current.CancellationToken);
        app.MapWebApi();
        await app.StartAsync(TestContext.Current.CancellationToken);
        var host = new WebApiUnderTest(app) { Scan = scan };
        host.Accounts = app.Services.GetRequiredService<IAccounts>();
        return host;
    }

    public IAccounts Accounts { get; private set; } = null!;

    public T Get<T>()
        where T : notnull => _app.Services.GetRequiredService<T>();

    public async Task AddAsync(string username, AccountRoles roles, IReadOnlyList<int>? roots = null) =>
        Assert.Equal(
            AccountChange.Done,
            await Accounts.AddAsync(new Account(username) { Roles = roles, MusicRootIds = roots }, Password, TestContext.Current.CancellationToken));

    /// <summary>A browser: it keeps the session cookie the server sets.</summary>
    public Browser OpenBrowser() => new(Server.CreateClient());

    public async ValueTask DisposeAsync() => await _app.DisposeAsync();
}

internal sealed class Browser(HttpClient client)
{
    public string? Cookie { get; private set; }

    public string? SetCookie { get; private set; }

    public void ForgetSetCookie() => SetCookie = null;

    public Task<HttpResponseMessage> GetAsync(string path) => SendAsync(HttpMethod.Get, path, null);

    public Task<HttpResponseMessage> PostAsync(string path, object? body = null) => SendAsync(HttpMethod.Post, path, body);

    public Task<HttpResponseMessage> PutAsync(string path, object? body = null) => SendAsync(HttpMethod.Put, path, body);

    public Task<HttpResponseMessage> DeleteAsync(string path) => SendAsync(HttpMethod.Delete, path, null);

    public async Task<HttpResponseMessage> SendAsync(
        HttpMethod method,
        string path,
        object? body,
        Action<HttpRequestMessage>? adjust = null)
    {
        using var request = new HttpRequestMessage(method, path);
        if (body is HttpContent content)
        {
            request.Content = content;
        }
        else if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        if (Cookie is not null)
        {
            request.Headers.Add("Cookie", Cookie);
        }

        adjust?.Invoke(request);
        var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        SetCookie = null;
        if (response.Headers.TryGetValues("Set-Cookie", out var cookies))
        {
            SetCookie = cookies.Single();
            var pair = SetCookie.Split(';')[0];
            Cookie = pair.EndsWith('=') ? null : pair;
        }

        return response;
    }

    public async Task<HttpResponseMessage> SignInAsync(string username, string password = WebApiUnderTest.Password) =>
        await PostAsync("/api/session", new { username, password });

    public static async Task<JsonElement> ReadAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).RootElement.Clone();
}

internal sealed class FakeScan : ILibraryScan
{
    public int Started { get; private set; }

    public Task<ScanState> GetStateAsync(MusicScope scope, CancellationToken cancellationToken) =>
        Task.FromResult(new ScanState(Started > 0, scope.RootIds?.Count ?? 100));

    public Task StartAsync(CancellationToken cancellationToken)
    {
        Started++;
        return Task.CompletedTask;
    }
}

internal sealed class FakeFolders : ILibraryFolders
{
    public Task<IReadOnlyList<MusicRoot>> GetRootsAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<MusicRoot>>([new(1, "Music"), new(2, "Audiobooks")]);

    public Task<DateTimeOffset> GetLastChangedAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<FolderContents> GetRootContentsAsync(MusicScope scope, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<FolderListing?> FindFolderAsync(string folderId, MusicScope scope, CancellationToken cancellationToken) => throw new NotSupportedException();
}

/// <summary>Takes what starts as a PNG and hands it back, as ffmpeg would a small one.</summary>
internal sealed class FakeScaler : IPictureScaler
{
    public Task<(byte[] Content, string ContentType)?> ScaleAsync(byte[] content, int size, CancellationToken cancellationToken) =>
        Task.FromResult<(byte[], string)?>(content.AsSpan().StartsWith(WebApiUnderTest.Png.AsSpan(0, 4)) ? (content, "image/png") : null);
}

internal sealed class FakeListenBrainz : IListenBrainzLinks, IListenBrainzImport
{
    public const string GoodToken = "good-token";

    private readonly Dictionary<string, ListenBrainzLink> _links = [];

    public Task<ListenBrainzLink?> FindAsync(Account account, CancellationToken cancellationToken) =>
        Task.FromResult(_links.GetValueOrDefault(account.Id));

    public Task<ListenBrainzLink?> LinkAsync(Account account, string token, CancellationToken cancellationToken)
    {
        if (token != GoodToken)
        {
            return Task.FromResult<ListenBrainzLink?>(null);
        }

        return Task.FromResult<ListenBrainzLink?>(_links[account.Id] = new("lb_" + account.Username));
    }

    public Task UnlinkAsync(Account account, CancellationToken cancellationToken)
    {
        _links.Remove(account.Id);
        return Task.CompletedTask;
    }

    public Task<ListenBrainzImportResult?> ImportAsync(Account account, CancellationToken cancellationToken) =>
        Task.FromResult(_links.ContainsKey(account.Id) ? new ListenBrainzImportResult(10, 8, 3, 2) : null);
}
