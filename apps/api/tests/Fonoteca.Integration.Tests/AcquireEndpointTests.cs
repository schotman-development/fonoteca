using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using Fonoteca.Api.Acquisition;
using Fonoteca.Api.Endpoints;
using Fonoteca.Download.Contract;
using Fonoteca.Domain.Acquisition;
using Fonoteca.Domain.Catalogue;
using Fonoteca.Fixtures;
using Fonoteca.Data;
using Fonoteca.Api.Library;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Fonoteca.Integration.Tests;

/// <summary>
/// The Acquire page's two buttons end to end: a fake download provider, a real disk and
/// a real catalogue.
/// </summary>
/// <remarks>
/// The failure these exist for: The provider names an album <c>Artist/Album</c>, the
/// album it upgrades or completes usually sits in exactly that folder, and the
/// download was refused as a merge of two editions before a track was fetched.
/// </remarks>
[Collection(nameof(PostgresCollection))]
public sealed class AcquireEndpointTests(PostgresFixture postgres) : IAsyncLifetime
{
    private string _connectionString = string.Empty;
    private string _root = string.Empty;
    private WebApplicationFactory<Program>? _factory;
    private readonly List<WebApplicationFactory<Program>> _extra = [];
    private FakeDownloadProvider _fake = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _connectionString = await postgres.CreateDatabaseAsync(Token);
        _root = Directory.CreateTempSubdirectory("fonoteca-acquire-").FullName;

        _fake.Audio = Corpus.IsAvailable ? await File.ReadAllBytesAsync(Corpus.Flac, Token) : [1, 2, 3, 4];

        _factory = CreateFactory(_fake);
        using var warm = _factory.CreateClient();
    }

    private WebApplicationFactory<Program> CreateFactory(FakeDownloadProvider fake, string prepareTimeoutMinutes = "30") =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.SignedIn();
            builder.UseSetting("ConnectionStrings:Fonoteca", _connectionString);
            builder.UseSetting("Fonoteca:LibraryPath", _root);
            builder.UseSetting("Fonoteca:ReplacedPath", _root + "-replaced");
            builder.UseSetting("Fonoteca:AllowFileReplacement", "true");
            builder.UseSetting("Fonoteca:WarmCandidates", "false");
            builder.UseSetting("Fonoteca:IdentifyAfterScan", "false");
            builder.UseSetting("Fonoteca:MusicBrainzContact", string.Empty);
            builder.UseSetting("Fonoteca:Acquisition:PollSeconds", "1");
            builder.UseSetting("Fonoteca:Acquisition:PrepareTimeoutMinutes", prepareTimeoutMinutes);
            builder.UseSetting($"Fonoteca:Acquisition:Providers:{fake.Id}:Url", fake.BaseAddress.ToString());
            builder.UseSetting($"Fonoteca:Acquisition:Providers:{fake.Id}:Token", "token");

            builder.ConfigureTestServices(services =>
            {
                services.AddHttpClient(DownloadProviders.ClientName(fake.Id)).ConfigurePrimaryHttpMessageHandler(() => fake);
                services.AddHttpClient(DownloadProviders.BytesClientName(fake.Id)).ConfigurePrimaryHttpMessageHandler(() => fake);
            });
        });

    public async ValueTask DisposeAsync()
    {
        if (_factory is not null) await _factory.DisposeAsync();

        foreach (var factory in _extra) await factory.DisposeAsync();

        foreach (var directory in new[] { _root, _root + "-replaced" })
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>One request, and for an accepted download its row once the worker is done with it.</summary>
    private async Task<Sent> SendAsync(HttpClient client, string url, object? body = null)
    {
        using var response = body is null
            ? await client.PostAsync(new Uri(url, UriKind.Relative), null, Token)
            : await client.PostAsJsonAsync(new Uri(url, UriKind.Relative), body, Token);

        if (response.StatusCode == HttpStatusCode.Accepted)
        {
            var job = (await response.Content.ReadFromJsonAsync<DownloadJobResponse>(Token))!;
            job = await SettleAsync(_factory!, client, job.Id);

            return new Sent(response.StatusCode, job, job.Result);
        }

        var refusal = response.StatusCode == HttpStatusCode.OK
            ? await response.Content.ReadFromJsonAsync<AlbumUpgrade>(Token)
            : null;

        return new Sent(response.StatusCode, null, refusal);
    }

    private sealed record Sent(HttpStatusCode Status, DownloadJobResponse? Job, AlbumUpgrade? Upgrade);

    private static readonly string[] Active = ["Queued", "Preparing", "Importing"];

    /// <summary>Wakes the worker until the row is no longer active.</summary>
    private async Task<DownloadJobResponse> SettleAsync(WebApplicationFactory<Program> factory, HttpClient client, Guid id, string[]? stopAt = null)
    {
        var worker = factory.Services.GetRequiredService<DownloadWorker>();
        var deadline = DateTime.UtcNow.AddSeconds(30);

        while (true)
        {
            worker.Wake();
            await Task.Delay(50, Token);

            var job = (await client.GetFromJsonAsync<DownloadJobResponse>(new Uri($"/api/acquire/downloads/{id}", UriKind.Relative), Token))!;

            if (stopAt is null ? !Active.Contains(job.State) : stopAt.Contains(job.State)) return job;

            Assert.True(DateTime.UtcNow < deadline, $"The download stayed {job.State}: {job.Message}");
        }
    }

    [Fact]
    public async Task AnUpgradeLandingInTheFolderItReplacesTakesItsPlace()
    {
        Assert.SkipUnless(Corpus.IsAvailable, "ffmpeg is not on PATH; source ~/.local/opt/env.sh.");

        await HeldAsync(Mp3(), "Fleetwood Mac/Rumours/01 - The Chain.mp3", "Fleetwood Mac/Rumours/02 - Dreams.mp3");
        await FileUnderRumoursAsync();

        using var client = _factory!.CreateClient();
        var sent = await SendAsync(client, "/api/acquire/fake/albums/1/upgrade", new UpgradeRequest("Fleetwood Mac/Rumours", 2));

        Assert.Equal(HttpStatusCode.Accepted, sent.Status);
        Assert.Equal("Done", sent.Job!.State);

        var body = sent.Upgrade;
        Assert.Equal(ReplacementVerdict.Replace, body!.Replacement!.Verdict);
        Assert.Equal(2, body.Replacement.Archived);

        var folder = Path.Combine(_root, "Fleetwood Mac", "Rumours");
        Assert.Equal(
            ["01 The Chain.flac", "02 Dreams.flac"],
            Directory.GetFiles(folder).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        Assert.False(Directory.Exists(Path.Combine(_root, AlbumFetch.ReplacementArea)));
    }

    /// <summary>
    /// A static playlist naming the old rip's file follows it to the new one of
    /// the same name in another format: the owner's choice, and only here.
    /// </summary>
    [Fact]
    public async Task APlaylistNamingTheOldRipFollowsItIntoTheNewFormat()
    {
        Assert.SkipUnless(Corpus.IsAvailable, "ffmpeg is not on PATH; source ~/.local/opt/env.sh.");

        await HeldAsync(Mp3(), "Fleetwood Mac/Rumours/01 The Chain.mp3", "Fleetwood Mac/Rumours/02 Dreams.mp3");
        await FileUnderRumoursAsync();

        var m3u = Path.Combine(_root, "Playlists", "Mix.m3u8");
        Directory.CreateDirectory(Path.GetDirectoryName(m3u)!);
        await File.WriteAllTextAsync(m3u, "#EXTM3U\n../Fleetwood Mac/Rumours/02 Dreams.mp3\n", Token);

        using var client = _factory!.CreateClient();
        var sent = await SendAsync(client, "/api/acquire/fake/albums/1/upgrade", new UpgradeRequest("Fleetwood Mac/Rumours", 2));

        Assert.Equal(HttpStatusCode.Accepted, sent.Status);
        Assert.Equal("Done", sent.Job!.State);
        Assert.Equal(ReplacementVerdict.Replace, sent.Upgrade!.Replacement!.Verdict);
        Assert.Equal("#EXTM3U\n../Fleetwood Mac/Rumours/02 Dreams.flac\n", await File.ReadAllTextAsync(m3u, Token));
    }

    [Fact]
    public async Task APlainDownloadOfAnAlbumHeldInPartCompletesIt()
    {
        Assert.SkipUnless(Corpus.IsAvailable, "ffmpeg is not on PATH; source ~/.local/opt/env.sh.");

        // One of two tracks, in the quality Qobuz sells: the Incomplete list's
        // case. Filed under no album, so a person confirms it is this one.
        await HeldAsync(Cd(), "Fleetwood Mac/Rumours/01 - The Chain.flac");

        using var client = _factory!.CreateClient();
        var askedSent = await SendAsync(client, "/api/acquire/fake/albums/1/download");

        var question = askedSent.Upgrade;
        Assert.Equal(ReplacementVerdict.Unconfirmed, question!.Replacement!.Verdict);
        Assert.DoesNotContain(_fake.Requests, request => request.Contains("/tracks/", StringComparison.Ordinal));

        var sent = await SendAsync(client, "/api/acquire/fake/albums/1/download?confirmed=true");

        Assert.Equal(HttpStatusCode.Accepted, sent.Status);
        Assert.Equal("Done", sent.Job!.State);

        var body = sent.Upgrade;
        Assert.Equal(ReplacementVerdict.Replace, body!.Replacement!.Verdict);
        Assert.Equal(
            ["01 The Chain.flac", "02 Dreams.flac"],
            Directory.GetFiles(Path.Combine(_root, "Fleetwood Mac", "Rumours"))
                .Select(Path.GetFileName)
                .Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task AnOfferOfFewerTracksThanTheAlbumHoldsKeepsItAndFetchesNothing()
    {
        await HeldAsync(
            Mp3(),
            "Fleetwood Mac/Rumours/01 - The Chain.mp3",
            "Fleetwood Mac/Rumours/02 - Dreams.mp3",
            "Fleetwood Mac/Rumours/12 - Silver Springs.mp3");
        await FileUnderRumoursAsync();

        using var client = _factory!.CreateClient();
        var sent = await SendAsync(client, "/api/acquire/fake/albums/1/download");

        var body = sent.Upgrade;

        Assert.Null(body!.Download);
        Assert.Equal(ReplacementVerdict.Incomplete, body.Replacement!.Verdict);
        Assert.True(File.Exists(Path.Combine(_root, "Fleetwood Mac", "Rumours", "12 - Silver Springs.mp3")));
    }

    [Fact]
    public async Task AnInterruptedDownloadIsResumedRatherThanReplacingItself()
    {
        Assert.SkipUnless(Corpus.IsAvailable, "ffmpeg is not on PATH; source ~/.local/opt/env.sh.");

        // The first track of a plain download, catalogued by a scan since.
        await HeldAsync(Cd(), "Fleetwood Mac/Rumours/01 The Chain.flac");

        using var client = _factory!.CreateClient();
        var sent = await SendAsync(client, "/api/acquire/fake/albums/1/download");

        var body = sent.Upgrade;

        Assert.Null(body!.Replacement);
        Assert.Equal(1, body.Download!.Downloaded);
        Assert.False(Directory.Exists(_root + "-replaced"));
        Assert.Equal(
            ["01 The Chain.flac", "02 Dreams.flac"],
            Directory.GetFiles(Path.Combine(_root, "Fleetwood Mac", "Rumours"))
                .Select(Path.GetFileName)
                .Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task AReplacementQobuzRefusesPartWayLeavesNothingHidden()
    {
        Assert.SkipUnless(Corpus.IsAvailable, "ffmpeg is not on PATH; source ~/.local/opt/env.sh.");

        await HeldAsync(Mp3(), "Fleetwood Mac/Rumours/01 - The Chain.mp3", "Fleetwood Mac/Rumours/02 - Dreams.mp3");
        await FileUnderRumoursAsync();
        _fake.Rejected.Add("56");

        using var client = _factory!.CreateClient();
        var sent = await SendAsync(client, "/api/acquire/fake/albums/1/download");

        // An expired token is not about one track: the album stops and the row says why.
        Assert.Equal("Failed", sent.Job!.State);
        Assert.Contains("authentication", sent.Job.Message, StringComparison.Ordinal);
        Assert.False(Directory.Exists(Path.Combine(_root, AlbumFetch.ReplacementArea)));
        Assert.Equal(2, Directory.GetFiles(Path.Combine(_root, "Fleetwood Mac", "Rumours")).Length);
    }

    [Fact]
    public async Task AnAlbumHeldInTwoFoldersIsAPersonsChoiceAndFetchesNothing()
    {
        await HeldAsync(Mp3(), "Fleetwood Mac/Rumours/01 - The Chain.mp3", "Fleetwood Mac/Rumours (1977)/01 - The Chain.mp3");
        await FileUnderRumoursAsync();

        using var client = _factory!.CreateClient();
        var sent = await SendAsync(client, "/api/acquire/fake/albums/1/download");

        Assert.Equal(HttpStatusCode.Conflict, sent.Status);
        Assert.Equal(0, _fake.Count("POST", "/v1/downloads"));
    }

    [Fact]
    public async Task AnAlbumOfTheReleaseGroupReplacesWhateverItsTracksAreCalled()
    {
        Assert.SkipUnless(Corpus.IsAvailable, "ffmpeg is not on PATH; source ~/.local/opt/env.sh.");

        // Filed under Rumours, titled nothing like the shop's tracks: the
        // album is the release group, and the offer is better.
        await HeldAsync(Mp3(), "Fleetwood Mac/Rumours (1977)/01 - The Chain (Album Version).mp3", "Fleetwood Mac/Rumours (1977)/02 - Songbird.mp3");
        await FileUnderRumoursAsync();

        using var client = _factory!.CreateClient();
        var sent = await SendAsync(client, "/api/acquire/fake/albums/1/download");

        var body = sent.Upgrade;

        Assert.Equal(ReplacementVerdict.Replace, body!.Replacement!.Verdict);
        Assert.Equal(2, body.Replacement.Archived);
        Assert.Equal(
            ["01 The Chain.flac", "02 Dreams.flac"],
            Directory.GetFiles(Path.Combine(_root, "Fleetwood Mac", "Rumours (1977)"))
                .Select(Path.GetFileName)
                .Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task ADownloadSaidToBeSeparateLandsBesideTheAlbumHeld()
    {
        Assert.SkipUnless(Corpus.IsAvailable, "ffmpeg is not on PATH; source ~/.local/opt/env.sh.");

        await HeldAsync(Mp3(), "Fleetwood Mac/Rumours (1977)/01 - The Chain.mp3", "Fleetwood Mac/Rumours (1977)/02 - Dreams.mp3");
        await FileUnderRumoursAsync();

        using var client = _factory!.CreateClient();
        var sent = await SendAsync(client, "/api/acquire/fake/albums/1/download?separate=true");

        var body = sent.Upgrade;

        Assert.Null(body!.Replacement);
        Assert.Equal("Fleetwood Mac/Rumours", body.Download!.Folder);
        Assert.Equal(2, Directory.GetFiles(Path.Combine(_root, "Fleetwood Mac", "Rumours (1977)")).Length);
    }

    [Fact]
    public async Task AnAlbumOfTheSameTitleBilledOtherwiseIsAskedAboutAndMayBeDownloadedBeside()
    {
        Assert.SkipUnless(Corpus.IsAvailable, "ffmpeg is not on PATH; source ~/.local/opt/env.sh.");

        // Somebody else's Rumours, in CD with three tracks: Qobuz's is no
        // upgrade of it, and may be another album entirely.
        await HeldAsync(
            Cd(),
            "Someone/Rumours (1977)/01 - Intro.flac",
            "Someone/Rumours (1977)/02 - Middle.flac",
            "Someone/Rumours (1977)/03 - End.flac");
        await FileUnderRumoursAsync(artist: "Someone Else");

        using var client = _factory!.CreateClient();
        var askedSent = await SendAsync(client, "/api/acquire/fake/albums/1/download");

        var question = askedSent.Upgrade;
        Assert.Equal(ReplacementVerdict.SameTitle, question!.Replacement!.Verdict);

        var sent = await SendAsync(client, "/api/acquire/fake/albums/1/download?separate=true");

        var body = sent.Upgrade;
        Assert.Equal("Fleetwood Mac/Rumours", body!.Download!.Folder);
        Assert.Equal(3, Directory.GetFiles(Path.Combine(_root, "Someone", "Rumours (1977)")).Length);
    }

    [Fact]
    public async Task APressRepeatedWhileTheFirstIsRunningIsTheSameDownload()
    {
        _fake.Preparing = true;
        using var client = _factory!.CreateClient();

        using var first = await client.PostAsync(new Uri("/api/acquire/fake/albums/1/download", UriKind.Relative), null, Token);
        using var second = await client.PostAsync(new Uri("/api/acquire/fake/albums/1/download", UriKind.Relative), null, Token);

        Assert.Equal(HttpStatusCode.Accepted, first.StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, second.StatusCode);

        var one = await first.Content.ReadFromJsonAsync<DownloadJobResponse>(Token);
        var two = await second.Content.ReadFromJsonAsync<DownloadJobResponse>(Token);

        Assert.Equal(one!.Id, two!.Id);

        await using var db = PostgresFixture.CreateContext(_connectionString);
        Assert.Equal(1, await db.DownloadJobs.CountAsync(Token));

        // A double-click must not start the provider twice either.
        _fake.Preparing = false;
        await SettleAsync(_factory!, client, one.Id);
        Assert.Equal(1, _fake.Count("POST", "/v1/downloads"));
    }

    [Fact]
    public async Task ADownloadStoppedWhileTheProviderPreparesIsForgottenByBoth()
    {
        _fake.Preparing = true;
        using var client = _factory!.CreateClient();

        using var accepted = await client.PostAsync(new Uri("/api/acquire/fake/albums/1/download", UriKind.Relative), null, Token);
        var job = (await accepted.Content.ReadFromJsonAsync<DownloadJobResponse>(Token))!;

        await SettleAsync(_factory!, client, job.Id, stopAt: ["Preparing"]);

        using var cancelled = await client.DeleteAsync(new Uri($"/api/acquire/downloads/{job.Id}", UriKind.Relative), Token);

        Assert.Equal(HttpStatusCode.NoContent, cancelled.StatusCode);

        var after = await client.GetFromJsonAsync<DownloadJobResponse>(new Uri($"/api/acquire/downloads/{job.Id}", UriKind.Relative), Token);
        Assert.Equal("Cancelled", after!.State);
        Assert.Equal(1, _fake.Count("DELETE", "/v1/downloads/"));
        Assert.Empty(Directory.GetFiles(_root, "*", SearchOption.AllDirectories));

        // The worker must not bring it back.
        _fake.Preparing = false;
        _factory!.Services.GetRequiredService<DownloadWorker>().Wake();
        await Task.Delay(300, Token);
        Assert.Equal("Cancelled", (await client.GetFromJsonAsync<DownloadJobResponse>(new Uri($"/api/acquire/downloads/{job.Id}", UriKind.Relative), Token))!.State);
    }

    [Fact]
    public async Task AReadyDownloadWaitsForTheLibraryRatherThanBeingRefused()
    {
        using var client = _factory!.CreateClient();
        var gate = _factory!.Services.GetRequiredService<LibraryWorkGate>();

        Assert.True(gate.TryEnter("test.pass", out var lease));

        using var accepted = await client.PostAsync(new Uri("/api/acquire/fake/albums/1/download", UriKind.Relative), null, Token);
        Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
        var job = (await accepted.Content.ReadFromJsonAsync<DownloadJobResponse>(Token))!;

        await SettleAsync(_factory!, client, job.Id, stopAt: ["Importing"]);
        _factory!.Services.GetRequiredService<DownloadWorker>().Wake();
        await Task.Delay(500, Token);
        var waiting = (await client.GetFromJsonAsync<DownloadJobResponse>(new Uri($"/api/acquire/downloads/{job.Id}", UriKind.Relative), Token))!;

        Assert.Contains("Waiting", waiting.Message, StringComparison.Ordinal);
        Assert.Empty(Directory.GetFiles(_root, "*", SearchOption.AllDirectories));

        // Releasing the gate is what wakes it: nothing here nudges the worker.
        lease.Dispose();

        var done = await SettleAsync(_factory!, client, job.Id);

        Assert.Equal("Done", done.State);
        Assert.Equal(2, Directory.GetFiles(Path.Combine(_root, "Fleetwood Mac", "Rumours")).Length);
    }

    [Fact]
    public async Task ADownloadLeftPreparingByARestartIsCarriedOnAndFinished()
    {
        // The rows are the worklist: nothing is in memory that a row does not say.
        await _factory!.DisposeAsync();
        _factory = null;

        var id = Guid.CreateVersion7();

        await using (var db = PostgresFixture.CreateContext(_connectionString))
        {
            db.DownloadJobs.Add(new DownloadJob
            {
                Id = id,
                Provider = "fake",
                AlbumId = "1",
                Title = "Rumours",
                Artist = "Fleetwood Mac",
                ActorId = "test",
                State = DownloadJobState.Preparing,
                ProviderDownloadId = "d:1",
                CreatedUtc = DateTimeOffset.UtcNow,
                UpdatedUtc = DateTimeOffset.UtcNow,
            });

            await db.SaveChangesAsync(Token);
        }

        _factory = CreateFactory(_fake);
        using var client = _factory.CreateClient();

        var done = await SettleAsync(_factory, client, id);

        Assert.Equal("Done", done.State);
        Assert.Equal(0, _fake.Count("POST", "/v1/downloads"));
        Assert.Equal(2, Directory.GetFiles(Path.Combine(_root, "Fleetwood Mac", "Rumours")).Length);
    }

    [Fact]
    public async Task AProviderThatDoesNotDescribeAlbumsLandsFilesUnfiledAndHasThemScanned()
    {
        Assert.SkipUnless(Corpus.IsAvailable, "ffmpeg is not on PATH; source ~/.local/opt/env.sh.");

        var video = new FakeDownloadProvider(describesAlbums: false, extension: "flac") { Audio = _fake.Audio };
        var factory = CreateFactory(video);
        _extra.Add(factory);

        using var client = factory.CreateClient();
        using var accepted = await client.PostAsync(new Uri("/api/acquire/fake/albums/1/download", UriKind.Relative), null, Token);
        var job = (await accepted.Content.ReadFromJsonAsync<DownloadJobResponse>(Token))!;

        var done = await SettleAsync(factory, client, job.Id);

        Assert.Equal("Done", done.State);

        // Nothing the provider said about the album is believed: no filing.
        Assert.Null(done.Result!.Filing);

        // And the scan ran, so the files are rows the passes will decide.
        await using var db = PostgresFixture.CreateContext(_connectionString);
        var rows = await db.MediaFiles.ToListAsync(Token);

        Assert.Equal(2, rows.Count);
        Assert.All(rows, row => Assert.Null(row.ReleaseGroupId));
        Assert.All(rows, row => Assert.Null(row.RecordingId));
    }

    /// <summary>Starts a download of album 1 against a provider and waits for the row to leave the active states.</summary>
    private async Task<(DownloadJobResponse Job, FakeDownloadProvider Provider)> RunAsync(
        Action<FakeDownloadProvider> arrange, string prepareTimeoutMinutes = "30", string albumId = "1")
    {
        var provider = new FakeDownloadProvider { Audio = _fake.Audio };
        arrange(provider);

        var factory = CreateFactory(provider, prepareTimeoutMinutes);
        _extra.Add(factory);

        var client = factory.CreateClient();
        using var accepted = await client.PostAsync(new Uri($"/api/acquire/fake/albums/{albumId}/download", UriKind.Relative), null, Token);
        Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
        var job = (await accepted.Content.ReadFromJsonAsync<DownloadJobResponse>(Token))!;

        return (await SettleAsync(factory, client, job.Id), provider);
    }

    [Fact]
    public async Task ATitleWithANulAndAnOverlongArtistAreStoredCleanAndClamped()
    {
        var (job, _) = await RunAsync(provider => provider.Albums["1"] = new AlbumBody(
            "1", "Ru\0mours" + new string('x', 900), new string('a', 900), [], null, "album", null, null,
            2, 1, null, provider.Quality, provider.Tracks));

        Assert.DoesNotContain('\0', job.Title);
        Assert.True(job.Title.Length <= 500);
        Assert.True(job.State == "Done", $"{job.State}: {job.Message}");
    }

    [Fact]
    public async Task AProviderPreparingForEverEndsFailedWhenNothingMovesForTheTimeout()
    {
        var (job, _) = await RunAsync(provider => provider.Preparing = true, prepareTimeoutMinutes: "0");

        Assert.Equal("Failed", job.State);
        Assert.False(string.IsNullOrWhiteSpace(job.Message));
    }

    [Fact]
    public async Task AnUnknownProviderStateFailsTheJobWithAMessage()
    {
        var (job, _) = await RunAsync(provider => provider.StateOverride = "cooking");

        Assert.Equal("Failed", job.State);
        Assert.Contains("cooking", job.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AFailedStartIsNeverPostedTwice()
    {
        var (job, provider) = await RunAsync(provider => provider.StartStatus = HttpStatusCode.ServiceUnavailable);

        Assert.Equal("Failed", job.State);
        Assert.Equal(1, provider.Count("POST", "/v1/downloads"));
    }

    [Theory]
    [InlineData(".")]
    [InlineData("..")]
    public async Task ADownloadIdThatCollapsesAsAUrlSegmentFailsTheJob(string id)
    {
        var (job, provider) = await RunAsync(provider => provider.DownloadId = id);

        Assert.Equal("Failed", job.State);
        Assert.Equal(0, provider.Count("GET", "/v1/downloads"));
    }

    [Fact]
    public async Task EveryTrackFailingIsAFailedDownloadNotADoneOne()
    {
        var (job, _) = await RunAsync(provider =>
        {
            provider.Unavailable.Add("55");
            provider.Unavailable.Add("56");
        });

        Assert.Equal("Failed", job.State);
        Assert.False(string.IsNullOrWhiteSpace(job.Message));
    }

    [Fact]
    public async Task AnOpenCircuitIsA502NotAStackTrace()
    {
        var provider = new FakeDownloadProvider { Throws = new Polly.CircuitBreaker.BrokenCircuitException("open") };
        var factory = CreateFactory(provider);
        _extra.Add(factory);
        using var client = factory.CreateClient();

        using var search = await client.GetAsync(new Uri("/api/acquire/fake/albums?query=x", UriKind.Relative), Token);
        using var listing = await client.GetAsync(new Uri("/api/acquire/providers", UriKind.Relative), Token);

        Assert.Equal(HttpStatusCode.BadGateway, search.StatusCode);
        Assert.Equal(HttpStatusCode.OK, listing.StatusCode);
    }

    [Fact]
    public async Task ConcurrentPressesOfTheSameAlbumMakeOneRowAndOnePost()
    {
        using var client = _factory!.CreateClient();
        var presses = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ =>
            client.PostAsync(new Uri("/api/acquire/fake/albums/1/download", UriKind.Relative), null, Token)));

        var ids = new HashSet<Guid>();
        foreach (var press in presses)
        {
            Assert.Equal(HttpStatusCode.Accepted, press.StatusCode);
            ids.Add((await press.Content.ReadFromJsonAsync<DownloadJobResponse>(Token))!.Id);
        }

        Assert.Single(ids);
        await SettleAsync(_factory, client, ids.Single());
        Assert.Equal(1, _fake.Count("POST", "/v1/downloads"));
    }

    [Theory]
    [InlineData("/api/acquire/nosuch/albums?query=x")]
    [InlineData("/api/acquire/nosuch/albums/1")]
    public async Task AnUnconfiguredProviderIs404(string url)
    {
        using var client = _factory!.CreateClient();
        using var response = await client.GetAsync(new Uri(url, UriKind.Relative), Token);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Empty(_fake.Requests);
    }

    [Theory]
    [InlineData("%2E")]
    [InlineData("%2E%2E")]
    public async Task ADotSegmentAlbumIdIsRefused(string id)
    {
        using var client = _factory!.CreateClient();
        using var response = await client.PostAsync(new Uri($"/api/acquire/fake/albums/{id}/download", UriKind.Relative), null, Token);

        Assert.True(response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.NotFound or HttpStatusCode.MethodNotAllowed, response.StatusCode.ToString());
        Assert.Empty(_fake.Requests);
    }

    /// <summary>Files every held row under a Rumours billed to the artist given, as attribution would.</summary>
    private async Task FileUnderRumoursAsync(string artist = "Fleetwood Mac")
    {
        await using var db = PostgresFixture.CreateContext(_connectionString);

        var billed = new Artist { Id = ArtistId.New(), Name = artist };
        var group = new ReleaseGroup { Id = ReleaseGroupId.New(), Title = "Rumours", FirstReleaseYear = 1977 };

        db.Artists.Add(billed);
        db.ReleaseGroups.Add(group);
        db.ArtistCredits.Add(new ArtistCredit
        {
            Id = Guid.CreateVersion7(),
            ArtistId = billed.Id,
            ReleaseGroupId = group.Id,
            Position = 0,
        });

        foreach (var row in await db.MediaFiles.ToListAsync(Token)) row.ReleaseGroupId = group.Id;

        await db.SaveChangesAsync(Token);
    }

    [Fact]
    public async Task AnOfferNoBetterThanTheAlbumHeldFetchesNothing()
    {
        await HeldAsync(Cd(), "Fleetwood Mac/Rumours/01 - The Chain.flac", "Fleetwood Mac/Rumours/02 - Dreams.flac");
        await FileUnderRumoursAsync();

        // Kept from an earlier attempt to resume, and no longer wanted.
        var kept = Path.Combine(_root, AlbumFetch.ReplacementArea, "fake-1");
        Directory.CreateDirectory(kept);
        await File.WriteAllTextAsync(Path.Combine(kept, "01 The Chain.flac.part"), "half", Token);

        using var client = _factory!.CreateClient();
        var sent = await SendAsync(client, "/api/acquire/fake/albums/1/download");

        var body = sent.Upgrade;

        Assert.Null(body!.Download);
        Assert.Equal(ReplacementVerdict.NotBetter, body.Replacement!.Verdict);
        Assert.DoesNotContain(_fake.Requests, request => request.Contains("/tracks/", StringComparison.Ordinal));
        Assert.False(Directory.Exists(kept));
    }

    /// <summary>
    /// Files on disk with rows in the catalogue, measured as the probe pass
    /// would and identified by the title after the name's number and dash.
    /// </summary>
    private async Task HeldAsync(AudioQuality quality, params string[] paths)
    {
        await using var db = PostgresFixture.CreateContext(_connectionString);

        foreach (var path in paths)
        {
            var absolute = Path.Combine(_root, path);
            Directory.CreateDirectory(Path.GetDirectoryName(absolute)!);
            File.Copy(path.EndsWith(".mp3", StringComparison.Ordinal) ? Corpus.Mp3 : Corpus.Flac, absolute);

            var recording = new Recording
            {
                Id = RecordingId.New(),
                Title = System.Text.RegularExpressions.Regex.Replace(
                    Path.GetFileNameWithoutExtension(path), @"^\d+\s*-?\s*", string.Empty),
            };
            db.Recordings.Add(recording);

            db.MediaFiles.Add(new MediaFile
            {
                Id = MediaFileId.New(),
                Path = path,
                SizeBytes = new FileInfo(absolute).Length,
                LastModifiedUtc = DateTimeOffset.Parse("2026-01-01T00:00:00Z", CultureInfo.InvariantCulture),
                Quality = quality,
                RecordingId = recording.Id,
            });
        }

        await db.SaveChangesAsync(Token);
    }

    private static AudioQuality Mp3() => new()
    {
        Codec = "mp3",
        SampleRateHz = 44_100,
        Channels = 2,
        BitrateBps = 320_000,
        IsLossless = false,
    };

    private static AudioQuality Cd() => new()
    {
        Codec = "flac",
        SampleRateHz = 44_100,
        Channels = 2,
        BitDepth = 16,
        BitrateBps = 900_000,
        IsLossless = true,
    };
}
