using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Xml.Linq;
using Fonoteca.Data;
using Fonoteca.Domain.Catalogue;
using Fonoteca.Fixtures;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Fonoteca.Integration.Tests;

/// <summary>
/// Which songs and artists sound alike, over vectors fixed by hand so the
/// ranking is arithmetic a reader can check: no model and no TensorFlow.
/// </summary>
/// <remarks>
/// Two dimensions' worth of "sound" in three numbers: the blues artists sit
/// along the first axis, the orchestral one along the second, the mixed one
/// between. One file carries another model's vector, which must never be
/// compared with the rest.
/// </remarks>
[Collection(nameof(PostgresCollection))]
public sealed class SonicSimilarityEndpointTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string Password = "a-test-passphrase";
    private const string Credentials = "u=me&p=" + Password + "&v=1.16.1&c=test";
    private const string Model = "discogs-effnet-bs64-1";

    private string _connectionString = string.Empty;
    private string _root = string.Empty;
    private WebApplicationFactory<Program>? _factory;
    private readonly Dictionary<string, MediaFileId> _songs = [];
    private readonly Dictionary<string, ArtistId> _artists = [];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _connectionString = await postgres.CreateDatabaseAsync(Token).ConfigureAwait(false);
        _root = Directory.CreateTempSubdirectory("fonoteca-sonic-").FullName;

        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:Fonoteca", _connectionString);
            builder.UseSetting("Fonoteca:LibraryPath", _root);
            builder.UseSetting("Fonoteca:WarmCandidates", "false");
            builder.UseSetting("Fonoteca:MusicBrainzContact", string.Empty);
        });

        using (var warm = _factory.CreateClient())
        {
            using var boot = await warm.GetAsync(new Uri("/health", UriKind.Relative), Token).ConfigureAwait(false);
        }

        var (signedIn, _) = await _factory.SetUpAsync("me", Password, Token).ConfigureAwait(false);
        signedIn.Dispose();

        var db = PostgresFixture.CreateContext(_connectionString);
        await using (db.ConfigureAwait(false))
        {
            Seed(db, "Blues", ("a1", [1f, 0, 0], Model), ("a2", [0.9f, 0.1f, 0], Model), ("x1", [1f, 0, 0], "another-model"));
            Seed(db, "Blues Too", ("b1", [0.95f, 0.05f, 0], Model), ("b2", [0.8f, 0.2f, 0], Model));
            Seed(db, "Orchestra", ("c1", [0f, 1, 0], Model), ("c2", [0f, 0.9f, 0.4f], Model));
            Seed(db, "Mixed", ("d1", [0.5f, 0.5f, 0], Model));
            Seed(db, "Unheard", ("e1", null, null));

            await db.SaveChangesAsync(Token).ConfigureAwait(false);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_factory is not null) await _factory.DisposeAsync().ConfigureAwait(false);
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    private void Seed(FonotecaDbContext db, string name, params (string Key, float[]? Vector, string? Model)[] files)
    {
        var artist = new Artist { Id = ArtistId.New(), Name = name };
        var group = new ReleaseGroup { Id = ReleaseGroupId.New(), Title = name + " Album" };
        _artists[name] = artist.Id;

        db.Artists.Add(artist);
        db.ReleaseGroups.Add(group);
        db.ArtistCredits.Add(new ArtistCredit { Id = Guid.CreateVersion7(), ArtistId = artist.Id, ReleaseGroupId = group.Id, Position = 0 });

        foreach (var (key, vector, model) in files)
        {
            var file = new MediaFile
            {
                Id = MediaFileId.New(),
                Path = $"{name}/{name} Album/{key}.flac",
                SizeBytes = 1,
                LastModifiedUtc = DateTimeOffset.Parse("2026-01-01T00:00:00Z", CultureInfo.InvariantCulture),
                ReleaseGroupId = group.Id,
                Embedding = vector,
                EmbeddingModel = model,
                EmbeddingMeasuredUtc = DateTimeOffset.Parse("2026-01-02T00:00:00Z", CultureInfo.InvariantCulture),
            };

            _songs[key] = file.Id;
            db.MediaFiles.Add(file);
        }
    }

    private string Song(string key) => $"tr-{_songs[key].Value:N}";

    private string Artist(string name) => $"ar-{_artists[name].Value:N}";

    private string KeyOf(string wireId) => _songs.Single(pair => $"tr-{pair.Value.Value:N}" == wireId).Key;

    private async Task<JsonElement> JsonAsync(string route)
    {
        using var client = _factory!.CreateClient();
        using var response = await client.GetAsync(new Uri($"{route}&{Credentials}&f=json", UriKind.Relative), Token).ConfigureAwait(false);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        return JsonDocument.Parse(await response.Content.ReadAsStringAsync(Token).ConfigureAwait(false)).RootElement.GetProperty("subsonic-response").Clone();
    }

    private static string[] EntriesOf(JsonElement response, string list = "sonicMatch") =>
        [.. response.GetProperty(list).EnumerateArray().Select(match => match.GetProperty("entry").GetProperty("id").GetString()!)];

    [Fact]
    public async Task SimilarTracksAreTheNearestVectorsOfTheSameModelMostSimilarFirst()
    {
        var response = await JsonAsync($"/rest/getSonicSimilarTracks.view?id={Song("a1")}&count=4");

        Assert.Equal(["b1", "a2", "b2", "d1"], EntriesOf(response).Select(KeyOf));

        var similarities = response.GetProperty("sonicMatch").EnumerateArray().Select(match => match.GetProperty("similarity").GetDouble()).ToList();
        Assert.Equal(0.9986, similarities[0]);
        Assert.Equal(similarities.OrderByDescending(x => x), similarities);
    }

    [Fact]
    public async Task ASongWithNoVectorAnswersAnEmptyListAndAnUnknownOneIsNotFound()
    {
        var unheard = await JsonAsync($"/rest/getSonicSimilarTracks.view?id={Song("e1")}");
        Assert.Equal("ok", unheard.GetProperty("status").GetString());
        Assert.Empty(unheard.GetProperty("sonicMatch").EnumerateArray());

        var unknown = await JsonAsync("/rest/getSonicSimilarTracks.view?id=tr-nonsense");
        Assert.Equal(70, unknown.GetProperty("error").GetProperty("code").GetInt32());

        var similar = await JsonAsync($"/rest/getSimilarSongs.view?id={Song("e1")}");
        Assert.Empty(similar.GetProperty("similarSongs").GetProperty("song").EnumerateArray());
    }

    [Fact]
    public async Task SimilarTracksComeInXmlAsASonicMatchWithItsEntry()
    {
        using var client = _factory!.CreateClient();
        using var response = await client.GetAsync(new Uri($"/rest/getSonicSimilarTracks.view?id={Song("a1")}&count=1&{Credentials}", UriKind.Relative), Token);

        var match = XDocument.Parse(await response.Content.ReadAsStringAsync(Token)).Descendants().Single(element => element.Name.LocalName == "sonicMatch");

        Assert.Equal("0.9986", match.Attribute("similarity")!.Value);
        Assert.Equal(Song("b1"), match.Elements().Single(element => element.Name.LocalName == "entry").Attribute("id")!.Value);
    }

    [Fact]
    public async Task APathHasBothEndsAndTheSongsNearestEvenStepsBetween()
    {
        var response = await JsonAsync($"/rest/findSonicPath.view?startSongId={Song("a1")}&endSongId={Song("c1")}&count=4");

        Assert.Equal(["a1", "b2", "d1", "c1"], EntriesOf(response).Select(KeyOf));
        Assert.Equal(1.0, response.GetProperty("sonicMatch")[0].GetProperty("similarity").GetDouble());

        var short_ = await JsonAsync($"/rest/findSonicPath.view?startSongId={Song("a1")}&endSongId={Song("c1")}&count=2");
        Assert.Equal(["a1", "c1"], EntriesOf(short_).Select(KeyOf));
    }

    [Fact]
    public async Task APathNeedsBothSongsHeldAndBothHeardOfOneModel()
    {
        var unheard = await JsonAsync($"/rest/findSonicPath.view?startSongId={Song("a1")}&endSongId={Song("e1")}");
        Assert.Empty(unheard.GetProperty("sonicMatch").EnumerateArray());

        var mixedModels = await JsonAsync($"/rest/findSonicPath.view?startSongId={Song("a1")}&endSongId={Song("x1")}");
        Assert.Empty(mixedModels.GetProperty("sonicMatch").EnumerateArray());

        var unknown = await JsonAsync($"/rest/findSonicPath.view?startSongId={Song("a1")}&endSongId=tr-nonsense");
        Assert.Equal(70, unknown.GetProperty("error").GetProperty("code").GetInt32());

        var missing = await JsonAsync($"/rest/findSonicPath.view?startSongId={Song("a1")}");
        Assert.Equal(10, missing.GetProperty("error").GetProperty("code").GetInt32());
    }

    [Fact]
    public async Task SimilarSongsOfASongAreItsNeighbours()
    {
        var response = await JsonAsync($"/rest/getSimilarSongs.view?id={Song("a1")}&count=2");

        Assert.Equal(["b1", "a2"], response.GetProperty("similarSongs").GetProperty("song").EnumerateArray().Select(song => KeyOf(song.GetProperty("id").GetString()!)));
    }

    [Fact]
    public async Task SimilarSongsOfAnArtistAreNearTheirCentroidAndNeverTheirOwn()
    {
        var response = await JsonAsync($"/rest/getSimilarSongs2.view?id={Artist("Blues")}&count=3");

        Assert.Equal(["b1", "b2", "d1"], response.GetProperty("similarSongs2").GetProperty("song").EnumerateArray().Select(song => KeyOf(song.GetProperty("id").GetString()!)));

        var unheard = await JsonAsync($"/rest/getSimilarSongs2.view?id={Artist("Unheard")}");
        Assert.Empty(unheard.GetProperty("similarSongs2").GetProperty("song").EnumerateArray());
    }

    [Fact]
    public async Task SimilarSongsOfAnArtistTheCatalogueDoesNotHoldIsNotFound()
    {
        var unknown = await JsonAsync($"/rest/getSimilarSongs2.view?id=ar-{Guid.NewGuid():N}");
        Assert.Equal(70, unknown.GetProperty("error").GetProperty("code").GetInt32());

        var malformed = await JsonAsync("/rest/getSimilarSongs2.view?id=ar-nonsense");
        Assert.Equal(70, malformed.GetProperty("error").GetProperty("code").GetInt32());
    }

    [Fact]
    public async Task AnArtistsSimilarArtistsAreThoseWithTheNearestCentroid()
    {
        var info = await JsonAsync($"/rest/getArtistInfo2.view?id={Artist("Blues")}&count=2");

        Assert.Equal(
            [Artist("Blues Too"), Artist("Mixed")],
            info.GetProperty("artistInfo2").GetProperty("similarArtist").EnumerateArray().Select(artist => artist.GetProperty("id").GetString()));

        var older = await JsonAsync($"/rest/getArtistInfo.view?id={Artist("Blues")}&count=1");
        Assert.Equal(1, older.GetProperty("artistInfo").GetProperty("similarArtist").GetArrayLength());

        var unheard = await JsonAsync($"/rest/getArtistInfo2.view?id={Artist("Unheard")}");
        Assert.Empty(unheard.GetProperty("artistInfo2").GetProperty("similarArtist").EnumerateArray());
    }
}
