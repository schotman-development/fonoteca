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

    /// <summary>A rule asked of a value a song states picks that song: client #105, items 1-2 and 4-9.</summary>
    [Fact]
    public async Task ARuleReadsTheValueTheSongStates()
    {
        var group = new ReleaseGroup { Id = ReleaseGroupId.New(), Title = "Stated Album" };
        var singer = new Artist { Id = ArtistId.New(), Name = "Own Name", LatinName = "Latin Singer" };
        var composer = new Artist { Id = ArtistId.New(), Name = "Чайковский", LatinName = "Tchaikovsky", Mbid = new Mbid(Guid.NewGuid()) };
        var piece = new Work { Id = WorkId.New(), Title = "Suite" };
        var part = new Work { Id = WorkId.New(), Title = "Suite: Dance", ParentId = piece.Id };
        var recording = new Recording { Id = RecordingId.New(), Title = "Recording Title", WorkId = part.Id };
        var release = new Release { Id = ReleaseId.New(), Title = "Stated Album", ReleaseGroupId = group.Id };
        var track = new Track { Id = TrackId.New(), ReleaseId = release.Id, RecordingId = recording.Id, DiscNumber = 1, Position = 1, Title = "Track Title" };

        await using (var scope = _factory!.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<FonotecaDbContext>();

            db.AddRange(group, singer, composer, piece, part, recording, release, track);
            db.ArtistCredits.Add(new ArtistCredit { Id = Guid.NewGuid(), ArtistId = singer.Id, ReleaseGroupId = group.Id, CreditedAs = "As Printed", Position = 0 });
            db.Contributions.Add(new Contribution { Id = Guid.NewGuid(), WorkId = piece.Id, Type = "composer", ArtistMbid = composer.Mbid, Name = "Чайковский", Position = 0 });
            db.MediaFiles.Add(new MediaFile
            {
                Id = MediaFileId.New(),
                Path = "Stated/Album/01.flac",
                SizeBytes = 1,
                LastModifiedUtc = DateTimeOffset.UnixEpoch,
                RecordingId = recording.Id,
                ReleaseGroupId = group.Id,
                ReleaseId = release.Id,
                TrackId = track.Id,
                Quality = new AudioQuality { Codec = "flac", SampleRateHz = 44_100, Channels = 2, BitDepth = 16, BitrateBps = 320_500, IsLossless = true, Duration = TimeSpan.FromSeconds(200.4) },
                TempoAndKey = new TempoAndKey { Bpm = 119.5, BpmConfidence = 2 },
            });

            await db.SaveChangesAsync(Token);
        }

        async Task<JsonElement> Pick(string field, string op, string value) =>
            (await CallAsync(
                "createSmartPlaylist",
                ("name", Guid.NewGuid().ToString("N")),
                ("rules", $$"""{"match":"all","rules":[{"field":"album","operator":"is","value":"Stated Album"},{"field":"{{field}}","operator":"{{op}}","value":{{value}}}]}""")))
            .GetProperty("playlist");

        var song = (await Pick("title", "is", "\"Track Title\"")).GetProperty("entry")[0];

        Assert.Equal("Latin Singer", song.GetProperty("artists")[0].GetProperty("name").GetString());
        Assert.Equal("Latin Singer", song.GetProperty("albumArtists")[0].GetProperty("name").GetString());
        Assert.Equal("As Printed", song.GetProperty("displayAlbumArtist").GetString());
        Assert.Equal("Tchaikovsky", song.GetProperty("displayComposer").GetString());
        Assert.Equal(120, song.GetProperty("bpm").GetInt32());
        Assert.Equal(200, song.GetProperty("duration").GetInt32());
        Assert.Equal(320, song.GetProperty("bitRate").GetInt32());
        Assert.True(song.GetProperty("created").GetDateTimeOffset() > DateTimeOffset.UtcNow.AddDays(-1));

        foreach (var (field, op, value, songs) in new[]
        {
            ("title", "is", "\"Recording Title\"", 0),
            ("artist", "is", "\"Latin Singer\"", 1),
            ("artist", "is", "\"Own Name\"", 0),
            ("albumArtist", "is", "\"Latin Singer\"", 1),
            ("albumArtist", "is", "\"As Printed\"", 0),
            ("composer", "is", "\"Tchaikovsky\"", 1),
            ("composer", "isNot", "\"Tchaikovsky\"", 0),
            ("composer", "is", "\"Чайковский\"", 0),
            ("bpm", "is", "120", 1),
            ("duration", "is", "200", 1),
            ("bitRate", "is", "320", 1),
        })
        {
            var count = (await Pick(field, op, value)).GetProperty("songCount").GetInt32();

            Assert.True(songs == count, $"{field} {op} {value}: {count}");
        }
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
                var recording = new Recording { Id = RecordingId.New(), Title = $"Same Title {9 - position - (3 * disc)}" };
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

        const string rules = """{"match":"all","rules":[{"field":"title","operator":"startsWith","value":"Same Title"}],"sort":{"by":"playCount","descending":false}}""";
        var made = (await CallAsync("createSmartPlaylist", ("name", "Ties"), ("rules", rules))).GetProperty("playlist");

        Assert.Equal(
            [(1, 1), (1, 2), (2, 1)],
            made.GetProperty("entry").EnumerateArray().Select(entry => (entry.GetProperty("discNumber").GetInt32(), entry.GetProperty("track").GetInt32())));
    }

    /// <summary>A file with no pressing track ties on its tag numbers, whatever sorts it: client #105, item 3.</summary>
    [Theory]
    [InlineData("title")]
    [InlineData("playCount")]
    [InlineData("rating")]
    [InlineData("lastPlayed")]
    [InlineData("album")]
    [InlineData("year")]
    public async Task SongsWithNoTrackTieByTheirTagNumbers(string by)
    {
        var group = new ReleaseGroup { Id = ReleaseGroupId.New(), Title = "Tag Album" };

        await SeedAsync(db =>
        {
            db.ReleaseGroups.Add(group);

            // Seeded last first, so neither the id nor the title gives the order away.
            foreach (var (disc, position, title) in new[] { (2, 1, "A"), (1, 2, "B"), (1, 1, "C") })
            {
                var recording = new Recording { Id = RecordingId.New(), Title = by == "title" ? "Same" : title };

                db.Recordings.Add(recording);
                db.MediaFiles.Add(Held(recording, group, file =>
                {
                    file.TagDiscNumber = disc;
                    file.TagTrackNumber = position;
                }));
            }
        });

        var made = await MadeAsync("""{"field":"album","operator":"is","value":"Tag Album"}""", by);

        Assert.Equal(
            [(1, 1), (1, 2), (2, 1)],
            made.GetProperty("entry").EnumerateArray().Select(entry => (entry.GetProperty("discNumber").GetInt32(), entry.GetProperty("track").GetInt32())));
    }

    /// <summary>Where a song takes a value from its pressing, album or piece, so does the rule asked of it.</summary>
    [Fact]
    public async Task ARuleFollowsWhereASongTakesItsValueFrom()
    {
        var group = new ReleaseGroup { Id = ReleaseGroupId.New(), Title = "Fallback Album" };
        var release = new Release { Id = ReleaseId.New(), Title = "Fallback Album", ReleaseGroupId = group.Id };
        var onAlbum = new Artist { Id = ArtistId.New(), Name = "Album Billed" };
        var onPressing = new Artist { Id = ArtistId.New(), Name = "Pressing Billed" };
        var piece = new Work { Id = WorkId.New(), Title = "Piece" };
        var part = new Work { Id = WorkId.New(), Title = "Piece: Part", ParentId = piece.Id };
        var composed = new Recording { Id = RecordingId.New(), Title = "Composed", WorkId = part.Id };
        var plain = new Recording { Id = RecordingId.New(), Title = "Plain", Duration = TimeSpan.FromSeconds(500) };
        var track = new Track { Id = TrackId.New(), ReleaseId = release.Id, RecordingId = plain.Id, DiscNumber = 1, Position = 1, Length = TimeSpan.FromSeconds(100.4) };

        await SeedAsync(db =>
        {
            db.AddRange(group, release, onAlbum, onPressing, piece, part, composed, plain, track);
            db.ArtistCredits.Add(new ArtistCredit { Id = Guid.NewGuid(), ArtistId = onAlbum.Id, ReleaseGroupId = group.Id, Position = 0 });
            db.ArtistCredits.Add(new ArtistCredit { Id = Guid.NewGuid(), ArtistId = onPressing.Id, ReleaseId = release.Id, Position = 0 });
            db.Contributions.Add(new Contribution { Id = Guid.NewGuid(), WorkId = piece.Id, Type = "composer", Name = "Of The Piece", Position = 0 });
            db.Contributions.Add(new Contribution { Id = Guid.NewGuid(), RecordingId = composed.Id, Type = "composer", Name = "Of The Recording", Position = 0 });
            db.MediaFiles.Add(Held(composed, group, file => file.Quality = Lasting(100.6)));
            db.MediaFiles.Add(Held(plain, group, file =>
            {
                file.ReleaseId = release.Id;
                file.TrackId = track.Id;
            }));
        });

        foreach (var (rule, titles) in new (string, string[])[]
        {
            ("""{"field":"artist","operator":"is","value":"Pressing Billed"}""", ["Plain"]),
            ("""{"field":"artist","operator":"is","value":"Album Billed"}""", ["Composed"]),
            ("""{"field":"composer","operator":"is","value":"Of The Recording"}""", ["Composed"]),
            ("""{"field":"composer","operator":"is","value":"Of The Piece"}""", []),
            ("""{"field":"duration","operator":"is","value":100}""", ["Plain"]),
            ("""{"field":"duration","operator":"is","value":101}""", ["Composed"]),
        })
        {
            var picked = (await MadeAsync(rule, "title")).GetProperty("songCount").GetInt32() == 0
                ? []
                : (await MadeAsync(rule, "title")).GetProperty("entry").EnumerateArray().Select(entry => entry.GetProperty("title").GetString()!).ToArray();

            Assert.True(titles.SequenceEqual(picked), $"{rule}: {string.Join(", ", picked)}");
        }

        // The track's length, 100 s, sorts before the probe's 101.
        var byLength = await MadeAsync("""{"field":"album","operator":"is","value":"Fallback Album"}""", "duration");

        Assert.Equal(["Plain", "Composed"], byLength.GetProperty("entry").EnumerateArray().Select(entry => entry.GetProperty("title").GetString()));
    }

    private async Task SeedAsync(Action<FonotecaDbContext> seed)
    {
        await using var scope = _factory!.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FonotecaDbContext>();

        seed(db);
        await db.SaveChangesAsync(Token);
    }

    private static MediaFile Held(Recording recording, ReleaseGroup group, Action<MediaFile> with)
    {
        var file = new MediaFile
        {
            Id = MediaFileId.New(),
            Path = $"Held/{Guid.NewGuid():N}.flac",
            SizeBytes = 1,
            LastModifiedUtc = DateTimeOffset.UnixEpoch,
            RecordingId = recording.Id,
            ReleaseGroupId = group.Id,
        };

        with(file);

        return file;
    }

    private static AudioQuality Lasting(double seconds) =>
        new() { Codec = "flac", SampleRateHz = 44_100, Channels = 2, BitDepth = 16, BitrateBps = 900_000, IsLossless = true, Duration = TimeSpan.FromSeconds(seconds) };

    private async Task<JsonElement> MadeAsync(string rule, string by) =>
        (await CallAsync(
            "createSmartPlaylist",
            ("name", Guid.NewGuid().ToString("N")),
            ("rules", $$$"""{"match":"all","rules":[{{{rule}}}],"sort":{"by":"{{{by}}}","descending":false}}""")))
        .GetProperty("playlist");

    private async Task<JsonElement> CallAsync(string method, params (string Name, string Value)[] parameters)
    {
        using var client = _factory!.CreateClient();

        var query = string.Concat(parameters.Select(parameter => $"&{parameter.Name}={Uri.EscapeDataString(parameter.Value)}"));

        using var response = await client.GetAsync(new Uri($"/rest/{method}.view?{Credentials}&f=json{query}", UriKind.Relative), Token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        return JsonDocument.Parse(await response.Content.ReadAsStringAsync(Token)).RootElement.GetProperty("subsonic-response").Clone();
    }
}
