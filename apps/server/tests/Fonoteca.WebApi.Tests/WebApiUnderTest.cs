using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Fonoteca.Acquisition.Download;
using Fonoteca.Acquisition.Follow;
using Fonoteca.Acquisition.Upgrade;
using Fonoteca.Acquisition.Wanted;
using Fonoteca.Kernel.Facts;
using Fonoteca.Kernel.Jobs;
using Fonoteca.Kernel.NeedsYou;
using Fonoteca.Library.Browsing;
using Fonoteca.Library.Catalogue;
using Fonoteca.Library.Catalogue.MusicBrainz;
using Fonoteca.Library.Duplicates;
using Fonoteca.Library.Identify;
using Fonoteca.Library.Incomplete;
using Fonoteca.Library.Insights;
using Fonoteca.Library.Lists;
using Fonoteca.Library.Organise;
using Fonoteca.Library.Playlists;
using Fonoteca.Library.Quality.Integrity;
using Fonoteca.Library.Retrieval;
using Fonoteca.Library.Scan;
using Fonoteca.Library.Statistics;
using Fonoteca.Library.Transcoding;
using Fonoteca.Library.Works;
using Fonoteca.Library.Writing;
using Fonoteca.Listening;
using Fonoteca.Listening.Accounts;
using Fonoteca.Listening.ListenBrainz;
using Fonoteca.Plugins;
using Fonoteca.Sdk.Downloads;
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
        builder.Services.AddSingleton<FakePlugins>();
        builder.Services.AddSingleton<IPlugins>(services => services.GetRequiredService<FakePlugins>());
        builder.Services.AddSingleton<FakeDownloads>();
        builder.Services.AddSingleton<IDownloads>(services => services.GetRequiredService<FakeDownloads>());
        builder.Services.AddSingleton<FakeFollowing>();
        builder.Services.AddSingleton<IFollows>(services => services.GetRequiredService<FakeFollowing>());
        builder.Services.AddSingleton<IWanted>(services => services.GetRequiredService<FakeFollowing>());
        builder.Services.AddSingleton<ILibraryScan>(scan);
        builder.Services.AddSingleton<ILibraryFolders, FakeFolders>();
        builder.Services.AddSingleton<IPictureScaler, FakeScaler>();
        builder.Services.AddSingleton(listenBrainz);
        builder.Services.AddSingleton<FakeMedia>();
        builder.Services.AddSingleton<IMediaFiles>(services => services.GetRequiredService<FakeMedia>());
        builder.Services.AddSingleton<FakeTranscoder>();
        builder.Services.AddSingleton<ITranscoder>(services => services.GetRequiredService<FakeTranscoder>());
        builder.Services.AddSingleton<FakeCatalogue>();
        builder.Services.AddSingleton<FakeWorks>();
        builder.Services.AddSingleton<ILibraryWorks>(services => services.GetRequiredService<FakeWorks>());
        builder.Services.AddSingleton<ILibraryComposers>(services => services.GetRequiredService<FakeWorks>());
        builder.Services.AddSingleton<ILibraryArtists>(services => services.GetRequiredService<FakeCatalogue>());
        builder.Services.AddSingleton<ILibraryAlbums>(services => services.GetRequiredService<FakeCatalogue>());
        builder.Services.AddSingleton<ILibrarySongs>(services => services.GetRequiredService<FakeCatalogue>());
        builder.Services.AddSingleton<ILibraryFiles>(services => services.GetRequiredService<FakeCatalogue>());
        builder.Services.AddSingleton<ILibraryFind>(services => services.GetRequiredService<FakeCatalogue>());
        builder.Services.AddSingleton<ILibraryStatistics>(services => services.GetRequiredService<FakeCatalogue>());
        builder.Services.AddSingleton<ILibraryMusicBrainz>(services => services.GetRequiredService<FakeCatalogue>());
        builder.Services.AddSingleton<ILibraryReleaseCalendar>(services => services.GetRequiredService<FakeCatalogue>());
        builder.Services.AddSingleton<TimeProvider>(new FixedDay());
        builder.Services.AddSingleton<ILibraryBiographies>(services => services.GetRequiredService<FakeCatalogue>());
        builder.Services.AddSingleton<IPasses, FakePasses>();
        builder.Services.AddSingleton<FakeFlow>();
        builder.Services.AddSingleton<IFlow>(services => services.GetRequiredService<FakeFlow>());
        builder.Services.AddSingleton<FakeActivity>();
        builder.Services.AddSingleton<Fonoteca.Kernel.Events.IActivity>(services => services.GetRequiredService<FakeActivity>());
        builder.Services.AddSingleton<INeedsYou, FakeNeedsYou>();
        builder.Services.AddSingleton<FakeDuplicates>();
        builder.Services.AddSingleton<IDuplicates>(services => services.GetRequiredService<FakeDuplicates>());
        builder.Services.AddSingleton<FakeIncompleteAlbums>();
        builder.Services.AddSingleton<IIncompleteAlbums>(services => services.GetRequiredService<FakeIncompleteAlbums>());
        builder.Services.AddSingleton<FakeUnidentifiedFolders>();
        builder.Services.AddSingleton<IUnidentifiedFolders>(services => services.GetRequiredService<FakeUnidentifiedFolders>());
        builder.Services.AddSingleton<IDamagedFiles, FakeDamagedFiles>();
        builder.Services.AddSingleton<ISystemFacts, FakeSystemFacts>();
        builder.Services.AddSingleton<FakeWriting>();
        builder.Services.AddSingleton<ILibraryWriting>(services => services.GetRequiredService<FakeWriting>());
        builder.Services.AddSingleton<IFileManager>(services => services.GetRequiredService<FakeWriting>());
        builder.Services.AddSingleton<FakePlaylists>();
        builder.Services.AddSingleton<ILibraryPlaylists>(services => services.GetRequiredService<FakePlaylists>());
        builder.Services.AddSingleton<IPlaylistImprovements>(services => services.GetRequiredService<FakePlaylists>());
        builder.Services.AddSingleton<ILibraryLists>(services => services.GetRequiredService<FakePlaylists>());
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

    public async ValueTask DisposeAsync()
    {
        await _app.DisposeAsync();

        // Each test has a database of its own and PostgreSQL a limit on clients: a pool outlives its context.
        Npgsql.NpgsqlConnection.ClearAllPools();
    }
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

/// <summary>Answers as a module with one provider, "qobuz", and one album, "al-1", would.</summary>
internal sealed class FakeDownloads : IDownloads
{
    private static readonly OfferedQuality Flac = new(true);

    private static readonly DownloadJob Job = new(
        Guid.Parse("11111111-1111-1111-1111-111111111111"),
        "qobuz",
        "al-1",
        "Artist",
        "Title",
        DownloadState.AwaitingAnswer,
        0,
        null,
        [],
        null,
        DateTimeOffset.UnixEpoch,
        DateTimeOffset.UnixEpoch);

    public List<bool> Answers { get; } = [];

    public Task<IReadOnlyList<ProviderInfo>> GetProvidersAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ProviderInfo>>([new ProviderInfo("qobuz", "Qobuz", "1", true, true, true)]);

    public Task<IReadOnlyList<OfferedAlbumSummary>?> SearchAsync(string providerId, string query, CancellationToken cancellationToken) =>
        providerId == "broken"
            ? throw new ProviderException("The provider could not be reached")
            : Task.FromResult<IReadOnlyList<OfferedAlbumSummary>?>(
                providerId == "qobuz" ? [new OfferedAlbumSummary("al-1", "Title", "Artist", 2000, 1, null, Flac)] : null);

    public Task<OfferedAlbum?> FindAlbumAsync(string providerId, string albumId, CancellationToken cancellationToken) =>
        Task.FromResult<OfferedAlbum?>(
            providerId == "qobuz" && albumId == "al-1"
                ? new OfferedAlbum("al-1", "Title", "Artist", ["Artist"], null, null, null, null, 0, 1, null, Flac, [])
                : null);

    public Task<StartResult> StartAsync(string providerId, string albumId, IReadOnlyList<string>? trackIds, CancellationToken cancellationToken) =>
        Task.FromResult(
            providerId != "qobuz" ? new StartResult(StartOutcome.NoSuchProvider)
            : albumId == "busy" ? new StartResult(StartOutcome.AlreadyActive, Job)
            : albumId != "al-1" ? new StartResult(StartOutcome.NoSuchAlbum)
            : new StartResult(StartOutcome.Started, Job));

    public Task<IReadOnlyList<DownloadJob>> GetAllAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<DownloadJob>>([Job]);

    public Task<DownloadJob?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult<DownloadJob?>(id == Job.Id ? Job : null);

    public Task<AnswerOutcome> AnswerAsync(Guid id, bool fileAnyway, CancellationToken cancellationToken)
    {
        Answers.Add(fileAnyway);
        return Task.FromResult(id == Job.Id ? AnswerOutcome.Done : AnswerOutcome.NoSuchDownload);
    }

    public Task<bool> CancelAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult(false);

    public List<(string AlbumId, string Replaces)> Replacements { get; } = [];

    public List<string> Controlled { get; } = [];

    /// <summary>What a retry answers.</summary>
    public RetryOutcome Retried { get; set; } = RetryOutcome.Done;

    public Task<StartResult> StartReplacementAsync(string providerId, string albumId, string replacesAlbumId, CancellationToken cancellationToken)
    {
        Replacements.Add((albumId, replacesAlbumId));
        return Task.FromResult(
            replacesAlbumId == "cd" ? new StartResult(StartOutcome.NotAnUpgrade)
            : replacesAlbumId == "gone" ? new StartResult(StartOutcome.NoSuchHeldAlbum)
            : replacesAlbumId == "locked" ? new StartResult(StartOutcome.ReplacementNotAllowed)
            : new StartResult(StartOutcome.Started, Job));
    }

    public Task<bool> PauseAsync(Guid id, CancellationToken cancellationToken)
    {
        Controlled.Add($"pause {id}");
        return Task.FromResult(false);
    }

    public Task<bool> ResumeAsync(Guid id, CancellationToken cancellationToken)
    {
        Controlled.Add($"resume {id}");
        return Task.FromResult(id == Job.Id);
    }

    public Task<int> PauseAllAsync(CancellationToken cancellationToken)
    {
        Controlled.Add("pause all");
        return Task.FromResult(2);
    }

    public Task<int> ResumeAllAsync(CancellationToken cancellationToken)
    {
        Controlled.Add("resume all");
        return Task.FromResult(1);
    }

    public Task<RetryOutcome> RetryAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(id == Job.Id ? Retried : RetryOutcome.NoSuchDownload);
}

/// <summary>One plugin, "sample", with a setting and a secret.</summary>
internal sealed class FakePlugins : IPlugins
{
    public bool IsEnabled { get; private set; }

    public Dictionary<string, string?> Kept { get; } = [];

    public Task<IReadOnlyList<PluginView>> GetAllAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<PluginView>>(
        [
            new PluginView("Broken", null, null, "No such assembly", false, []),
            new PluginView(
                "sample",
                "sample",
                "Sample",
                null,
                IsEnabled,
                [new SettingView("greeting", "Greeting", false, Kept.ContainsKey("greeting"), Kept.GetValueOrDefault("greeting")), new SettingView("token", "Token", true, Kept.ContainsKey("token"), null)]),
        ]);

    public Task<bool> SetEnabledAsync(string pluginId, bool isEnabled, CancellationToken cancellationToken)
    {
        IsEnabled = pluginId == "sample" ? isEnabled : IsEnabled;
        return Task.FromResult(pluginId == "sample");
    }

    public Task<SettingsOutcome> SetSettingsAsync(string pluginId, IReadOnlyDictionary<string, string?> values, CancellationToken cancellationToken)
    {
        if (pluginId != "sample")
        {
            return Task.FromResult(SettingsOutcome.NoSuchPlugin);
        }

        if (values.Keys.Any(name => name is not ("greeting" or "token")))
        {
            return Task.FromResult(SettingsOutcome.UnknownSetting);
        }

        foreach (var (name, value) in values)
        {
            Kept[name] = value;
        }

        return Task.FromResult(SettingsOutcome.Done);
    }
}

/// <summary>Follows and wanted albums kept in memory, each as the account that asked.</summary>
internal sealed class FakeFollowing : IFollows, IWanted
{
    public List<(string Account, string Name)> Followed { get; } = [];

    public List<string> Refreshed { get; } = [];

    public List<(string Account, string Artist, string Title)> Dismissals { get; } = [];

    public Task<IReadOnlyList<Follow>> GetAsync(string accountId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Follow>>([.. Followed.Where(follow => follow.Account == accountId).Select(follow => new Follow(follow.Name, DateTimeOffset.UnixEpoch))]);

    public Task<FollowOutcome> AddAsync(string accountId, string name, CancellationToken cancellationToken)
    {
        if (name == "")
        {
            return Task.FromResult(FollowOutcome.BadName);
        }

        if (Followed.Contains((accountId, name)))
        {
            return Task.FromResult(FollowOutcome.AlreadyFollowed);
        }

        Followed.Add((accountId, name));
        return Task.FromResult(FollowOutcome.Added);
    }

    public Task<bool> RemoveAsync(string accountId, string name, CancellationToken cancellationToken) =>
        Task.FromResult(Followed.Remove((accountId, name)));

    Task<WantedList> IWanted.GetAsync(string accountId, CancellationToken cancellationToken) =>
        Task.FromResult(new WantedList(
            [new WantedAlbum("Artist", "Title", 2000, [new WantedOffer("qobuz", "al-1", 1, null, new OfferedQuality(true))])],
            [],
            [],
            null));

    public List<(string Account, NewWant Want)> Wants { get; } = [];

    public Task<WantOutcome> WantAsync(string accountId, NewWant want, CancellationToken cancellationToken)
    {
        Wants.Add((accountId, want));
        return Task.FromResult(want.Artist == "" ? WantOutcome.Invalid : want.Title == "twice" ? WantOutcome.AlreadyWanted : WantOutcome.Added);
    }

    public Task<bool> UnwantAsync(string accountId, string artist, string title, CancellationToken cancellationToken) =>
        Task.FromResult(Wants.RemoveAll(want => want.Account == accountId && want.Want.Artist == artist && want.Want.Title == title) > 0);

    public Task<WantedOfferDetail?> FindOfferAsync(string providerId, string albumId, string? heldAlbumId, CancellationToken cancellationToken) =>
        albumId == "broken" ? throw new ProviderException("The provider could not be reached")
        : Task.FromResult<WantedOfferDetail?>(albumId == "al-1"
            ? new WantedOfferDetail(providerId, albumId, "Title", "Artist", 2000, null, "FLAC 16/44.1", true, null, [new OfferedTrackHeld("t1", 1, 1, "One", 1000, true, heldAlbumId == "held")])
            : null);

    public Task RefreshAsync(string accountId, CancellationToken cancellationToken)
    {
        Refreshed.Add(accountId);
        return Task.CompletedTask;
    }

    public Task<bool> DismissAsync(string accountId, string artist, string title, CancellationToken cancellationToken)
    {
        if (artist == "")
        {
            return Task.FromResult(false);
        }

        Dismissals.Add((accountId, artist, title));
        return Task.FromResult(true);
    }

    public Task<bool> RestoreAsync(string accountId, string artist, string title, CancellationToken cancellationToken) =>
        Task.FromResult(Dismissals.RemoveAll(dismissal => dismissal == (accountId, artist, title)) > 0);
}

/// <summary>10 December 2026, so a default span is one a test can state.</summary>
internal sealed class FixedDay : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);
}
