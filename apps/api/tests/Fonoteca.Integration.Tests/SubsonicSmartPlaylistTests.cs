using System.Globalization;
using System.Net;
using System.Text.Json;
using Fonoteca.Data;
using Fonoteca.Domain.Catalogue;
using Fonoteca.Fixtures;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Fonoteca.Integration.Tests;

/// <summary>
/// <c>fonotecaSmartPlaylists</c>: what a client that writes its own rules gets.
/// </summary>
[Collection(nameof(PostgresCollection))]
public sealed class SubsonicSmartPlaylistTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string Credentials = "u=me&p=a-test-passphrase&v=1.16.1&c=test";
    private const string Foolish = """{"match":"all","rules":[{"field":"title","operator":"contains","value":"foolish"}],"sort":{"by":"title","descending":false}}""";

    private string _root = string.Empty;
    private WebApplicationFactory<Program>? _factory;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        var connectionString = await postgres.CreateDatabaseAsync(Token);
        _root = Directory.CreateTempSubdirectory("fonoteca-smart-subsonic-").FullName;

        // A root with nothing in it looks unmounted, and nothing is written to one.
        var held = Path.Combine(_root, "Bill Evans", "Waltz for Debby");
        Directory.CreateDirectory(held);
        await File.WriteAllTextAsync(Path.Combine(held, "01 My Foolish Heart.flac"), new string('x', 4096), Token);

        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:Fonoteca", connectionString);
            builder.UseSetting("Fonoteca:LibraryPath", _root);
            builder.UseSetting("Fonoteca:WarmCandidates", "false");
            builder.UseSetting("Fonoteca:MusicBrainzContact", string.Empty);
        });

        using (var warm = _factory.CreateClient())
        {
            using var boot = await warm.GetAsync(new Uri("/health", UriKind.Relative), Token);
        }

        (await _factory.SetUpAsync("me", "a-test-passphrase", Token)).Item1.Dispose();

        await using var db = PostgresFixture.CreateContext(connectionString);

        var recording = new Recording { Id = RecordingId.New(), Title = "My Foolish Heart" };

        db.Recordings.Add(recording);
        db.MediaFiles.Add(new MediaFile
        {
            Id = MediaFileId.New(),
            Path = "Bill Evans/Waltz for Debby/01 My Foolish Heart.flac",
            SizeBytes = 4096,
            LastModifiedUtc = DateTimeOffset.Parse("2026-01-01T00:00:00Z", CultureInfo.InvariantCulture),
            RecordingId = recording.Id,
            Quality = new AudioQuality { Codec = "flac", SampleRateHz = 44_100, Channels = 2, BitDepth = 16, BitrateBps = 900_000, IsLossless = true, Duration = TimeSpan.FromSeconds(292) },
        });

        // No recording: a file the catalogue knows nothing about is no song a rule can pick.
        db.MediaFiles.Add(new MediaFile
        {
            Id = MediaFileId.New(),
            Path = "Somebody/Scanned/01 Nameless.flac",
            SizeBytes = 256,
            LastModifiedUtc = DateTimeOffset.Parse("2026-01-02T00:00:00Z", CultureInfo.InvariantCulture),
        });

        await db.SaveChangesAsync(Token);
    }

    public async ValueTask DisposeAsync()
    {
        if (_factory is not null) await _factory.DisposeAsync();

        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public async Task TheExtensionIsAdvertisedAtVersionsOneAndTwo()
    {
        var response = await CallAsync("getOpenSubsonicExtensions");

        var smart = response.GetProperty("openSubsonicExtensions").EnumerateArray()
            .Single(extension => extension.GetProperty("name").GetString() == "fonotecaSmartPlaylists");

        Assert.Equal([1, 2], smart.GetProperty("versions").EnumerateArray().Select(version => version.GetInt32()));
    }

    [Fact]
    public async Task APlaylistMadeFromRulesHoldsTheSongsTheyPickAndSaysWhatItIs()
    {
        var made = (await CallAsync("createSmartPlaylist", ("name", "Foolish"), ("rules", Foolish))).GetProperty("playlist");
        var id = made.GetProperty("id").GetString()!;

        Assert.True(made.GetProperty("smart").GetBoolean());
        Assert.True(made.GetProperty("readonly").GetBoolean());
        Assert.Equal(1, made.GetProperty("songCount").GetInt32());
        Assert.Equal("My Foolish Heart", made.GetProperty("entry")[0].GetProperty("title").GetString());
        Assert.Equal("all", made.GetProperty("smartRules").GetProperty("match").GetString());
        Assert.Equal(500, made.GetProperty("smartRules").GetProperty("limit").GetInt32());

        var read = (await CallAsync("getPlaylist", ("id", id))).GetProperty("playlist");

        Assert.Equal(made.GetProperty("smartRules").ToString(), read.GetProperty("smartRules").ToString());

        var listed = (await CallAsync("getPlaylists")).GetProperty("playlists").GetProperty("playlist").EnumerateArray()
            .Single(playlist => playlist.GetProperty("id").GetString() == id);

        Assert.True(listed.GetProperty("smart").GetBoolean());
        Assert.Equal(1, listed.GetProperty("songCount").GetInt32());
        Assert.Equal(292, listed.GetProperty("duration").GetInt32());
    }

    [Theory]
    [InlineData("""{"match":"all","rules":[{"field":"format","operator":"is","value":"flac"}]}""", 1)]
    [InlineData("""{"match":"all","rules":[{"field":"format","operator":"is","value":"mp3"}]}""", 0)]
    [InlineData("""{"match":"all","rules":[{"field":"duration","operator":"greaterThan","value":292}]}""", 0)]
    [InlineData("""{"match":"all","rules":[{"field":"duration","operator":"greaterThan","value":291}]}""", 1)]
    [InlineData("""{"match":"all","rules":[{"field":"samplingRate","operator":"is","value":44100}]}""", 1)]
    [InlineData("""{"match":"all","rules":[{"field":"rating","operator":"lessThan","value":1}]}""", 1)]
    [InlineData("""{"match":"all","rules":[{"field":"lastPlayed","operator":"never"}]}""", 1)]
    [InlineData("""{"match":"all","rules":[{"field":"favourite","operator":"is","value":true}]}""", 0)]
    [InlineData("""{"match":"all","rules":[{"field":"added","operator":"after","value":"2000-01-01"}]}""", 1)]
    [InlineData("""{"match":"all","rules":[{"field":"added","operator":"before","value":"2000-01-01"}]}""", 0)]
    [InlineData("""{"match":"any","rules":[{"field":"title","operator":"is","value":"nothing"},{"match":"all","rules":[{"field":"title","operator":"startsWith","value":"my"},{"field":"added","operator":"inTheLast","value":{"amount":1,"unit":"years"}}]}]}""", 1)]
    public async Task EachWireRuleAsksTheCatalogueWhatItSays(string rules, int songs)
    {
        var made = (await CallAsync("createSmartPlaylist", ("name", Guid.NewGuid().ToString("N")), ("rules", rules))).GetProperty("playlist");

        Assert.Equal(songs, made.GetProperty("songCount").GetInt32());
    }

    [Fact]
    public async Task RulesTheServerCannotAskAreRefusedWithTheReason()
    {
        var response = await CallAsync(
            "createSmartPlaylist",
            ("name", "Wrong"),
            ("rules", """{"match":"all","rules":[{"field":"title","operator":"is","value":"x"},{"field":"year","operator":"equals","value":1}]}"""));

        Assert.Equal(10, response.GetProperty("error").GetProperty("code").GetInt32());
        Assert.Equal("Rule 2: unknown operator \"equals\" for field \"year\".", response.GetProperty("error").GetProperty("message").GetString());
    }

    [Fact]
    public async Task ASmartPlaylistTakesNoSongsButMayBeRenamedAndDeleted()
    {
        var id = (await CallAsync("createSmartPlaylist", ("name", "Before"), ("rules", Foolish))).GetProperty("playlist").GetProperty("id").GetString()!;

        var added = await CallAsync("updatePlaylist", ("playlistId", id), ("songIdToAdd", "so-0"));

        Assert.Equal(0, added.GetProperty("error").GetProperty("code").GetInt32());
        Assert.Equal("A smart playlist's songs come from its rules.", added.GetProperty("error").GetProperty("message").GetString());

        Assert.Equal("ok", (await CallAsync("updatePlaylist", ("playlistId", id), ("name", "After"))).GetProperty("status").GetString());
        Assert.Equal("After", (await CallAsync("getPlaylist", ("id", id))).GetProperty("playlist").GetProperty("name").GetString());

        Assert.Equal("ok", (await CallAsync("deletePlaylist", ("id", id))).GetProperty("status").GetString());
        Assert.Equal(70, (await CallAsync("getPlaylist", ("id", id))).GetProperty("error").GetProperty("code").GetInt32());
    }

    [Fact]
    public async Task UpdatingTheRulesChangesTheSongs()
    {
        var id = (await CallAsync("createSmartPlaylist", ("name", "Changing"), ("rules", Foolish))).GetProperty("playlist").GetProperty("id").GetString()!;

        var updated = await CallAsync(
            "updateSmartPlaylist",
            ("playlistId", id),
            ("rules", """{"match":"all","rules":[{"field":"title","operator":"is","value":"nothing"}]}"""));

        Assert.Equal("ok", updated.GetProperty("status").GetString());
        Assert.Equal(0, (await CallAsync("getPlaylist", ("id", id))).GetProperty("playlist").GetProperty("songCount").GetInt32());
    }

    [Fact]
    public async Task OnlyASmartPlaylistTakesNewRules()
    {
        var plain = await CallAsync("createPlaylist", ("name", "Plain"));
        Assert.True(plain.TryGetProperty("playlist", out var plainPlaylist), plain.ToString());
        var staticId = plainPlaylist.GetProperty("id").GetString()!;

        var wrongKind = await CallAsync("updateSmartPlaylist", ("playlistId", staticId), ("rules", Foolish));
        var missing = await CallAsync("updateSmartPlaylist", ("playlistId", "pl-" + Guid.NewGuid().ToString("N")), ("rules", Foolish));

        Assert.Equal(0, wrongKind.GetProperty("error").GetProperty("code").GetInt32());
        Assert.Equal("This playlist is not a smart playlist.", wrongKind.GetProperty("error").GetProperty("message").GetString());
        Assert.Equal(70, missing.GetProperty("error").GetProperty("code").GetInt32());
    }

    [Fact]
    public async Task SongsThatTieInASortComeOutByAlbumThenDiscThenTrack()
    {
        var release = new Release { Id = ReleaseId.New(), Title = "Tie Album" };
        var group = new ReleaseGroup { Id = ReleaseGroupId.New(), Title = "Tie Album" };
        release.ReleaseGroupId = group.Id;

        await using (var scope = _factory!.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<FonotecaDbContext>();

            db.ReleaseGroups.Add(group);
            db.Releases.Add(release);

            foreach (var (disc, position) in new[] { (2, 1), (1, 2), (1, 1) })
            {
                var recording = new Recording { Id = RecordingId.New(), Title = "Same Title" };
                var file = new MediaFile
                {
                    Id = MediaFileId.New(),
                    Path = $"Tie/{Guid.NewGuid():N}.flac",
                    SizeBytes = 1,
                    LastModifiedUtc = DateTimeOffset.UnixEpoch,
                    RecordingId = recording.Id,
                    ReleaseGroupId = group.Id,
                    ReleaseId = release.Id,
                };
                var track = new Track { Id = TrackId.New(), ReleaseId = release.Id, RecordingId = recording.Id, DiscNumber = disc, Position = position };

                file.TrackId = track.Id;
                db.Recordings.Add(recording);
                db.Tracks.Add(track);
                db.MediaFiles.Add(file);
            }

            await db.SaveChangesAsync(Token);
        }

        const string rules = """{"match":"all","rules":[{"field":"title","operator":"is","value":"Same Title"}],"sort":{"by":"title","descending":false}}""";
        var made = (await CallAsync("createSmartPlaylist", ("name", "Ties"), ("rules", rules))).GetProperty("playlist");

        Assert.Equal(
            [(1, 1), (1, 2), (2, 1)],
            made.GetProperty("entry").EnumerateArray().Select(entry => (entry.GetProperty("discNumber").GetInt32(), entry.GetProperty("track").GetInt32())));
    }

    private async Task<JsonElement> CallAsync(string method, params (string Name, string Value)[] parameters)
    {
        using var client = _factory!.CreateClient();

        var query = string.Concat(parameters.Select(parameter => $"&{parameter.Name}={Uri.EscapeDataString(parameter.Value)}"));

        using var response = await client.GetAsync(new Uri($"/rest/{method}.view?{Credentials}&f=json{query}", UriKind.Relative), Token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        return JsonDocument.Parse(await response.Content.ReadAsStringAsync(Token)).RootElement.GetProperty("subsonic-response").Clone();
    }
}
