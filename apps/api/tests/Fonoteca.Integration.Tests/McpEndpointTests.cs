using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using Fonoteca.Domain.Abstractions;
using Fonoteca.Domain.Catalogue;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Fonoteca.Integration.Tests;

/// <summary>
/// The MCP endpoint through the real host, spoken to by the SDK's own client.
/// </summary>
/// <remarks>
/// Four things are under test, and each is a way the endpoint could be quietly
/// wrong: who can reach it, which tools it offers, whose name a decision goes
/// under, and whether a structured argument arrives whole. The last one is here
/// because the tools are thin — every rule is in a handler the HTTP tests
/// already cover — so the binding is most of what can break.
/// </remarks>
[Collection(nameof(PostgresCollection))]
public sealed class McpEndpointTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string Secret = "test-token";

    /// <summary>
    /// Every tool, and by omission every one that must not exist: nothing that
    /// moves, trashes or uploads files, or buys anything.
    /// </summary>
    private static readonly string[] Tools =
    [
        "add_playlist_songs",
        "cancel_pass",
        "component_candidates",
        "create_playlist",
        "create_smart_playlist",
        "decide_component",
        "decide_recording",
        "delete_playlist",
        "download_album",
        "download_track",
        "edit_tags",
        "file_under_release",
        "folder_contents",
        "folder_tags",
        "get_album",
        "get_artist",
        "get_file",
        "get_offered_album",
        "get_playlist",
        "library_status",
        "list_albums",
        "list_artists",
        "list_download_providers",
        "list_downloads",
        "list_folder",
        "list_playlists",
        "mark_folder_unreleased",
        "musicbrainz_health",
        "open_questions",
        "preview_smart_playlist",
        "recording_candidates",
        "release_slots",
        "reopen_folder",
        "search_offered_albums",
        "search_releases",
        "set_album_genres",
        "set_folder_album",
        "set_recording_work",
        "start_flow",
        "start_pass",
        "undo_folder_edit",
        "update_playlist",
        "update_smart_playlist",
        "write_tags",
    ];

    private string _connectionString = string.Empty;
    private string _root = string.Empty;
    private WebApplicationFactory<Program>? _factory;

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _connectionString = await postgres.CreateDatabaseAsync(Cancel);
        _root = Directory.CreateTempSubdirectory("fonoteca-mcp-").FullName;
        _factory = Factory(Secret);

        using var warm = _factory.CreateClient();
    }

    public async ValueTask DisposeAsync()
    {
        if (_factory is not null) await _factory.DisposeAsync();

        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public async Task WithoutTheTokenNothingAnswers()
    {
        using var client = _factory!.CreateClient();

        using var bare = new HttpRequestMessage(HttpMethod.Post, "/mcp") { Content = Body() };
        using var none = await client.SendAsync(bare, Cancel);

        Assert.Equal(HttpStatusCode.Unauthorized, none.StatusCode);

        using var guessed = new HttpRequestMessage(HttpMethod.Post, "/mcp") { Content = Body() };
        guessed.Headers.Authorization = new("Bearer", "not-the-token");
        using var wrong = await client.SendAsync(guessed, Cancel);

        Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
    }

    /// <summary>
    /// No token configured is no endpoint — including for a client that sends an
    /// empty bearer, which would otherwise compare equal to the empty setting.
    /// </summary>
    [Fact]
    public async Task WithNoTokenConfiguredTheEndpointIsNotThere()
    {
        await using var off = Factory(string.Empty);
        using var client = off.CreateClient();

        using var request = new HttpRequestMessage(HttpMethod.Post, "/mcp") { Content = Body() };
        request.Headers.TryAddWithoutValidation("Authorization", "Bearer ");
        using var response = await client.SendAsync(request, Cancel);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task TheToolsAreTheListAndNothingElse()
    {
        await using var mcp = await ConnectAsync();

        var tools = await mcp.ListToolsAsync(cancellationToken: Cancel);

        Assert.Equal(Tools, tools.Select(tool => tool.Name).Order(StringComparer.Ordinal));
    }

    /// <summary>The flow chains every pass and ends completed; the playlists a tool makes are files the list finds.</summary>
    [Fact]
    public async Task AFlowRunsEveryStepAndAPlaylistIsMadeAndListed()
    {
        await using var mcp = await ConnectAsync();

        var started = await mcp.CallToolAsync(
            "start_flow",
            new Dictionary<string, object?> { ["writeTags"] = true },
            cancellationToken: Cancel);

        Assert.True(started.IsError is not true, Text(started));

        var state = string.Empty;

        for (var attempt = 0; attempt < 120 && state is not ("Completed" or "Failed" or "Cancelled"); attempt++)
        {
            await Task.Delay(500, Cancel);

            using var status = System.Text.Json.JsonDocument.Parse(Text(
                await mcp.CallToolAsync("library_status", cancellationToken: Cancel)));

            state = status.RootElement.GetProperty("flow").GetProperty("state").GetString() ?? string.Empty;
        }

        Assert.Equal("Completed", state);

        var made = await mcp.CallToolAsync(
            "create_smart_playlist",
            new Dictionary<string, object?>
            {
                ["name"] = "Everything",
                ["criteria"] = """{"rules":{"match":"All","rules":[]},"sort":"Added","reverse":false,"limit":null}""",
            },
            cancellationToken: Cancel);

        Assert.True(made.IsError is not true, Text(made));

        var listed = await mcp.CallToolAsync("list_playlists", cancellationToken: Cancel);

        Assert.Contains("Everything", Text(listed));
    }

    /// <summary>
    /// The point of <see cref="AgentCallerContext"/>: a folder dismissed through
    /// the endpoint is on record as the agent's, in the outcome and in the log.
    /// </summary>
    [Fact]
    public async Task ADecisionTakenThroughTheEndpointIsTheAgentsNotTheOwners()
    {
        MediaFileId id;

        await using (var db = PostgresFixture.CreateContext(_connectionString))
        {
            var open = new MediaFile
            {
                Id = MediaFileId.New(),
                Path = "Somebody/Mixtape/01 Side A.flac",
                SizeBytes = 9_000_000,
                LastModifiedUtc = DateTimeOffset.Parse("2026-01-01T00:00:00Z", CultureInfo.InvariantCulture),
                AcoustIdOutcome = AcoustIdOutcome.Unknown,
                AcoustIdCheckedUtc = DateTimeOffset.Parse("2026-02-01T10:00:00Z", CultureInfo.InvariantCulture),
            };

            id = open.Id;
            db.MediaFiles.Add(open);
            await db.SaveChangesAsync(Cancel);
        }

        await using var mcp = await ConnectAsync();

        var result = await mcp.CallToolAsync(
            "mark_folder_unreleased",
            new Dictionary<string, object?> { ["folder"] = "Somebody/Mixtape" },
            cancellationToken: Cancel);

        Assert.True(result.IsError is not true, Text(result));

        await using var check = PostgresFixture.CreateContext(_connectionString);

        var row = await check.MediaFiles.SingleAsync(file => file.Id == id, Cancel);

        Assert.Equal(AcoustIdOutcome.UnreleasedByAgent, row.AcoustIdOutcome);
        Assert.NotNull(row.IdentityDecidedUtc);
        Assert.NotNull(row.AcoustIdDecidedUtc);

        var actors = await check.DomainEvents.Select(entry => entry.ActorId).Distinct().ToListAsync(Cancel);

        Assert.Equal([AgentCallerContext.AgentId], actors);
    }

    /// <summary>
    /// An album an agent names is the agent's, so the owner can tell it from their own.
    /// </summary>
    [Fact]
    public async Task AnAlbumNamedThroughTheEndpointIsTheAgentsNotTheOwners()
    {
        await using (var db = PostgresFixture.CreateContext(_connectionString))
        {
            db.MediaFiles.Add(new MediaFile
            {
                Id = MediaFileId.New(),
                Path = "Somebody/Album/01.flac",
                SizeBytes = 9_000_000,
                LastModifiedUtc = DateTimeOffset.Parse("2026-01-01T00:00:00Z", CultureInfo.InvariantCulture),
            });

            await db.SaveChangesAsync(Cancel);
        }

        await using var mcp = await ConnectAsync();

        var result = await mcp.CallToolAsync(
            "set_folder_album",
            new Dictionary<string, object?> { ["folder"] = "Somebody/Album", ["release"] = Guid.NewGuid() },
            cancellationToken: Cancel);

        Assert.True(result.IsError is not true, Text(result));

        await using var check = PostgresFixture.CreateContext(_connectionString);

        var row = await check.MediaFiles.SingleAsync(Cancel);

        Assert.Equal(ReleaseAttributionOutcome.AlbumByAgent, row.AttributionOutcome);
        Assert.NotNull(row.ReleaseGroupId);
    }

    /// <summary>An album's genres an agent names are the agent's, and its list of names arrives whole.</summary>
    [Fact]
    public async Task AnAlbumsGenresNamedThroughTheEndpointAreTheAgentsNotTheOwners()
    {
        var album = ReleaseGroupId.New();

        await using (var db = PostgresFixture.CreateContext(_connectionString))
        {
            db.ReleaseGroups.Add(new ReleaseGroup { Id = album, Title = "Tokyo 1988" });
            await db.SaveChangesAsync(Cancel);
        }

        await using var mcp = await ConnectAsync();

        var result = await mcp.CallToolAsync(
            "set_album_genres",
            new Dictionary<string, object?> { ["album"] = album.Value, ["genres"] = new[] { "rock", "blues rock" } },
            cancellationToken: Cancel);

        Assert.True(result.IsError is not true, Text(result));

        await using var check = PostgresFixture.CreateContext(_connectionString);

        var row = await check.ReleaseGroups.SingleAsync(group => group.Id == album, Cancel);

        Assert.Equal("rock, blues rock", row.Genres);
        Assert.Equal(GenreSources.Agent, row.GenresSource);
    }

    /// <summary>A recording's work an agent names is the agent's.</summary>
    [Fact]
    public async Task ARecordingsWorkNamedThroughTheEndpointIsTheAgentsNotTheOwners()
    {
        var recording = RecordingId.New();

        await using (var db = PostgresFixture.CreateContext(_connectionString))
        {
            db.Recordings.Add(new Recording { Id = recording, Title = "Symphony No. 3 in F Major, Op. 90 IV. Allegro" });
            await db.SaveChangesAsync(Cancel);
        }

        await using var mcp = await ConnectAsync();

        var result = await mcp.CallToolAsync(
            "set_recording_work",
            new Dictionary<string, object?> { ["recording"] = recording.Value, ["work"] = AnyRelease.Work.Value },
            cancellationToken: Cancel);

        Assert.True(result.IsError is not true, Text(result));

        await using var check = PostgresFixture.CreateContext(_connectionString);

        var row = await check.Recordings.AsNoTracking().Include(r => r.Work).SingleAsync(r => r.Id == recording, Cancel);

        Assert.Equal(AnyRelease.Work, row.Work?.Mbid);
        Assert.Equal(WorkSources.Agent, row.WorkSource);
    }

    /// <summary>
    /// The seating arrives with all three fields bound.
    /// </summary>
    /// <remarks>
    /// Two distinct files on two distinct slots, neither file in the catalogue.
    /// Every field bound, the handler gets past both of its injectivity checks
    /// and answers that nothing in the set is open. A file id that failed to
    /// bind reads as the same empty guid twice and is refused as "named twice";
    /// a disc or position that failed to bind reads as the same slot twice.
    /// </remarks>
    [Fact]
    public async Task FilingPairsArriveWithEveryFieldBound()
    {
        await using var mcp = await ConnectAsync();

        using var pairs = JsonDocument.Parse(
            $$"""
            [
              { "file": "{{Guid.NewGuid()}}", "disc": 1, "position": 1 },
              { "file": "{{Guid.NewGuid()}}", "disc": 1, "position": 2 }
            ]
            """);

        var result = await mcp.CallToolAsync(
            "file_under_release",
            new Dictionary<string, object?>
            {
                ["release"] = Guid.NewGuid(),
                ["pairs"] = pairs.RootElement,
            },
            cancellationToken: Cancel);

        Assert.True(result.IsError);
        Assert.Contains("No open files in that set", Text(result), StringComparison.Ordinal);
    }

    private WebApplicationFactory<Program> Factory(string token) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.SignedIn();
            builder.UseSetting("ConnectionStrings:Fonoteca", _connectionString);
            builder.UseSetting("Fonoteca:LibraryPath", _root);
            builder.UseSetting("Fonoteca:WarmCandidates", "false");
            builder.UseSetting("Fonoteca:MusicBrainzContact", string.Empty);
            builder.UseSetting("Fonoteca:McpToken", token);

            builder.ConfigureTestServices(services =>
                services.AddSingleton<IMusicBrainzCatalogue>(new AnyRelease()));
        });

    private async Task<McpClient> ConnectAsync()
    {
        var http = _factory!.CreateClient();

        var transport = new HttpClientTransport(
            new HttpClientTransportOptions
            {
                Endpoint = new Uri(http.BaseAddress!, "/mcp"),
                TransportMode = HttpTransportMode.StreamableHttp,
                AdditionalHeaders = new Dictionary<string, string>
                {
                    ["Authorization"] = $"Bearer {Secret}",
                },
            },
            http,
            loggerFactory: null,
            ownsHttpClient: true);

        return await McpClient.CreateAsync(transport, cancellationToken: Cancel);
    }

    private static StringContent Body() => new("{}", Encoding.UTF8, "application/json");

    private static string Text(CallToolResult result) =>
        string.Join('\n', result.Content.OfType<TextContentBlock>().Select(block => block.Text));

    /// <summary>A MusicBrainz where every release id names one album, one work answers, and nothing else does.</summary>
    private sealed class AnyRelease : IMusicBrainzCatalogue
    {
        public static readonly Mbid Work = new(Guid.Parse("33333333-3333-4333-8333-333333333333"));

        public Task<MusicBrainzRelease?> GetReleaseAsync(Mbid id, CancellationToken cancellationToken = default) =>
            Task.FromResult<MusicBrainzRelease?>(new MusicBrainzRelease(
                id,
                "An Album",
                null,
                null,
                "Official",
                null,
                [],
                new Mbid(Guid.Parse("22222222-2222-4222-8222-222222222222")),
                "An Album",
                "Album",
                [],
                [],
                []));

        public Task<IReadOnlyList<MusicBrainzReleaseMatch>> SearchReleasesAsync(
            string query,
            int limit,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<MusicBrainzReleaseMatch>>([]);

        public Task<IReadOnlyList<MusicBrainzReleaseGroupMatch>> SearchReleaseGroupsAsync(
            string query,
            int limit,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<MusicBrainzReleaseGroupMatch>>([]);

        public Task<IReadOnlyList<MusicBrainzReleaseCandidate>> BrowseReleasesForReleaseGroupAsync(
            Mbid releaseGroup,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<MusicBrainzReleaseCandidate>>([]);

        public Task<MusicBrainzRecording?> GetRecordingAsync(Mbid id, CancellationToken cancellationToken = default) =>
            Task.FromResult<MusicBrainzRecording?>(null);

        public Task<MusicBrainzDiscography> BrowseReleaseGroupsForArtistAsync(
            Mbid artist,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new MusicBrainzDiscography([], Complete: true));

        public Task<IReadOnlyList<MusicBrainzReleaseCandidate>> BrowseReleasesForRecordingAsync(
            Mbid recording,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<MusicBrainzReleaseCandidate>>([]);

        public Task<MusicBrainzArtist?> GetArtistAsync(Mbid id, CancellationToken cancellationToken = default) =>
            Task.FromResult<MusicBrainzArtist?>(null);

        public Task<IReadOnlyList<string>?> GetReleaseGroupGenresAsync(Mbid id, CancellationToken cancellationToken = default) =>

            Task.FromResult<IReadOnlyList<string>?>([]);


        public Task<IReadOnlyList<Mbid>> RecordingsForIsrcAsync(string isrc, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<Mbid>>([]);

        public Task<MusicBrainzWork?> GetWorkAsync(Mbid id, CancellationToken cancellationToken = default) =>
            Task.FromResult(id == Work ? new MusicBrainzWork(Work, "Symphony no. 3 in F major, op. 90: IV. Allegro", null, []) : null);
    }
}
