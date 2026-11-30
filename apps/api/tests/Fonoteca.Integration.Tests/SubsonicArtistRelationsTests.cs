using System.Net;
using System.Text.Json;
using Fonoteca.Data;
using Fonoteca.Domain.Abstractions;
using Fonoteca.Domain.Catalogue;
using Fonoteca.Fixtures;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Fonoteca.Integration.Tests;

/// <summary>
/// <c>fonotecaArtistRelations</c>: a person's groups and a group's members from
/// MusicBrainz's <c>member of band</c>, kept on the artist; and the albums by
/// others holding a song the artist composed.
/// </summary>
[Collection(nameof(PostgresCollection))]
public sealed class SubsonicArtistRelationsTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string Credentials = "u=me&p=a-test-passphrase&v=1.16.1&c=test";

    private static readonly Mbid ClaptonMbid = new(Guid.Parse("11111111-0000-0000-0000-000000000001"));
    private static readonly Mbid CreamMbid = new(Guid.Parse("11111111-0000-0000-0000-000000000002"));
    private static readonly Mbid BruceMbid = new(Guid.Parse("11111111-0000-0000-0000-000000000003"));
    private static readonly Mbid YardbirdsMbid = new(Guid.Parse("11111111-0000-0000-0000-000000000004"));

    private readonly StubMusicBrainz _musicBrainz = new();
    private WebApplicationFactory<Program>? _factory;
    private string _connectionString = string.Empty;
    private ArtistId _clapton;
    private ArtistId _cream;
    private ArtistId _coverer;
    private ReleaseGroupId _wheelsOfFire;
    private ReleaseGroupId _coverAlbum;
    private MediaFileId _coverSong;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _connectionString = await postgres.CreateDatabaseAsync(Token);

        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:Fonoteca", _connectionString);
            builder.UseSetting("Fonoteca:WarmCandidates", "false");
            builder.UseSetting("Fonoteca:MusicBrainzContact", string.Empty);
            builder.ConfigureServices(services => services.Replace(ServiceDescriptor.Singleton<IMusicBrainzCatalogue>(_musicBrainz)));
        });

        using (var warm = _factory.CreateClient())
        {
            using var boot = await warm.GetAsync(new Uri("/health", UriKind.Relative), Token);
        }

        (await _factory.SetUpAsync("me", "a-test-passphrase", Token)).Item1.Dispose();

        await Seed();
    }

    public async ValueTask DisposeAsync()
    {
        if (_factory is not null) await _factory.DisposeAsync();
    }

    [Fact]
    public async Task TheExtensionIsAdvertised()
    {
        var response = await JsonAsync("getOpenSubsonicExtensions");

        Assert.Contains(
            response.GetProperty("openSubsonicExtensions").EnumerateArray(),
            extension => extension.GetProperty("name").GetString() == "fonotecaArtistRelations");
    }

    [Fact]
    public async Task APersonListsTheirGroupsWithYearsRolesAndTheAlbumsTheyAreOn()
    {
        var relations = (await JsonAsync("getArtistRelations", ("id", Wire(_clapton)))).GetProperty("artistRelations");

        Assert.Equal("person", relations.GetProperty("type").GetString());
        Assert.Empty(relations.GetProperty("members").EnumerateArray());

        var groups = relations.GetProperty("groups").EnumerateArray().ToList();

        Assert.Equal(["Yardbirds", "Cream"], groups.Select(group => group.GetProperty("name").GetString()));

        var cream = groups[1];

        Assert.Equal(Wire(_cream), cream.GetProperty("id").GetString());
        Assert.Equal(1966, cream.GetProperty("begin").GetInt32());
        Assert.Equal(1968, cream.GetProperty("end").GetInt32());
        Assert.Equal(["guitar", "vocals"], cream.GetProperty("roles").EnumerateArray().Select(role => role.GetString()));
        Assert.Equal(["al-" + _wheelsOfFire.Value.ToString("N")], cream.GetProperty("albumIds").EnumerateArray().Select(id => id.GetString()));

        Assert.False(groups[0].TryGetProperty("id", out _), "a group the library does not hold has no id");
        Assert.False(groups[0].TryGetProperty("end", out _), "an undated end is absent");
    }

    [Fact]
    public async Task AGroupListsItsMembersAndNoGroups()
    {
        var relations = (await JsonAsync("getArtistRelations", ("id", Wire(_cream)))).GetProperty("artistRelations");

        Assert.Equal("group", relations.GetProperty("type").GetString());
        Assert.Empty(relations.GetProperty("groups").EnumerateArray());
        Assert.Equal(["Jack Bruce"], relations.GetProperty("members").EnumerateArray().Select(member => member.GetProperty("name").GetString()));
    }

    [Fact]
    public async Task MusicBrainzIsAskedOnceAndAnAnswerIsKeptForGood()
    {
        await JsonAsync("getArtistRelations", ("id", Wire(_clapton)));
        await JsonAsync("getArtistRelations", ("id", Wire(_clapton)));

        Assert.Equal(1, _musicBrainz.Asked);
    }

    [Fact]
    public async Task AnArtistWithNoRelationsIsStampedAndNotAskedAgainThisWeek()
    {
        var first = (await JsonAsync("getArtistRelations", ("id", Wire(_coverer)))).GetProperty("artistRelations");
        await JsonAsync("getArtistRelations", ("id", Wire(_coverer)));

        Assert.Empty(first.GetProperty("groups").EnumerateArray());
        Assert.Empty(first.GetProperty("members").EnumerateArray());
        Assert.Equal(1, _musicBrainz.Asked);
    }

    [Fact]
    public async Task AMusicBrainzThatIsDownAnswersEmptyListsAndIsAskedAgainNextTime()
    {
        _musicBrainz.Down = true;

        var relations = (await JsonAsync("getArtistRelations", ("id", Wire(_clapton)))).GetProperty("artistRelations");

        Assert.Empty(relations.GetProperty("groups").EnumerateArray());

        _musicBrainz.Down = false;
        var again = (await JsonAsync("getArtistRelations", ("id", Wire(_clapton)))).GetProperty("artistRelations");

        Assert.Equal(2, again.GetProperty("groups").GetArrayLength());
    }

    [Fact]
    public async Task AnUnknownArtistIsNotFound()
    {
        var response = await JsonAsync("getArtistRelations", ("id", "ar-" + Guid.NewGuid().ToString("N")));

        Assert.Equal("failed", response.GetProperty("status").GetString());
        Assert.Equal(70, response.GetProperty("error").GetProperty("code").GetInt32());
    }

    [Fact]
    public async Task CoversAreAlbumsByOthersHoldingASongTheArtistComposedAndNeverTheirOwn()
    {
        var covers = (await JsonAsync("getArtistCovers", ("id", Wire(_clapton)))).GetProperty("artistCovers").GetProperty("album").EnumerateArray().ToList();

        var cover = Assert.Single(covers);

        Assert.Equal("al-" + _coverAlbum.Value.ToString("N"), cover.GetProperty("id").GetString());
        Assert.Equal(["tr-" + _coverSong.Value.ToString("N")], cover.GetProperty("coveredSongIds").EnumerateArray().Select(id => id.GetString()));
    }

    [Fact]
    public async Task AnArtistWhoComposedNothingHasNoCovers()
    {
        var covers = (await JsonAsync("getArtistCovers", ("id", Wire(_coverer)))).GetProperty("artistCovers");

        Assert.Equal(0, covers.TryGetProperty("album", out var albums) ? albums.GetArrayLength() : 0);
    }

    private static string Wire(ArtistId id) => "ar-" + id.Value.ToString("N");

    private async Task Seed()
    {
        await using var db = PostgresFixture.CreateContext(_connectionString);

        var clapton = new Artist { Id = ArtistId.New(), Name = "Eric Clapton", Mbid = ClaptonMbid, Type = "Person" };
        var cream = new Artist { Id = ArtistId.New(), Name = "Cream", Mbid = CreamMbid, Type = "Group" };
        var coverer = new Artist { Id = ArtistId.New(), Name = "The Coverers", Mbid = new Mbid(Guid.Parse("11111111-0000-0000-0000-000000000005")) };

        _clapton = clapton.Id;
        _cream = cream.Id;
        _coverer = coverer.Id;

        var wheels = Album("Wheels of Fire", cream, "Crossroads");
        _wheelsOfFire = wheels.Group.Id;

        var covers = Album("Clapton Covered", coverer, "Layla (cover)");
        _coverAlbum = covers.Group.Id;
        _coverSong = covers.File.Id;

        var own = Album("Unplugged", clapton, "Layla");

        // Clapton wrote Layla: his own album holds it too, and must not be a cover.
        var layla = new Work { Id = WorkId.New(), Title = "Layla" };
        covers.Recording.WorkId = layla.Id;
        own.Recording.WorkId = layla.Id;

        db.AddRange(clapton, cream, coverer, layla);
        db.AddRange(wheels.Group, wheels.Recording, wheels.File, covers.Group, covers.Recording, covers.File, own.Group, own.Recording, own.File);
        db.Contributions.Add(new Contribution
        {
            Id = Guid.CreateVersion7(),
            WorkId = layla.Id,
            Type = "composer",
            ArtistMbid = ClaptonMbid,
            Name = "Eric Clapton",
            Position = 0,
        });

        // Clapton played on Cream's album, which is what puts it on his Cream shelf.
        db.ArtistCredits.Add(new ArtistCredit { Id = Guid.CreateVersion7(), ArtistId = clapton.Id, RecordingId = wheels.Recording.Id, Position = 0 });

        await db.SaveChangesAsync(Token);

        static (ReleaseGroup Group, Recording Recording, MediaFile File) Album(string title, Artist billed, string song)
        {
            var group = new ReleaseGroup { Id = ReleaseGroupId.New(), Title = title };
            group.Credits.Add(new ArtistCredit { Id = Guid.CreateVersion7(), ArtistId = billed.Id, ReleaseGroupId = group.Id, Position = 0 });
            var recording = new Recording { Id = RecordingId.New(), Title = song };
            var file = new MediaFile
            {
                Id = MediaFileId.New(),
                Path = $"{billed.Name}/{title}/01 {song}.flac",
                SizeBytes = 1,
                LastModifiedUtc = DateTimeOffset.UnixEpoch,
                RecordingId = recording.Id,
                ReleaseGroupId = group.Id,
            };

            return (group, recording, file);
        }
    }

    private async Task<JsonElement> JsonAsync(string method, params (string Name, string Value)[] parameters)
    {
        using var client = _factory!.CreateClient();

        var query = string.Concat(parameters.Select(parameter => $"&{parameter.Name}={Uri.EscapeDataString(parameter.Value)}"));

        using var response = await client.GetAsync(new Uri($"/rest/{method}.view?{Credentials}&f=json{query}", UriKind.Relative), Token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        return JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(Token)).RootElement.GetProperty("subsonic-response").Clone();
    }

    /// <summary>Answers an artist lookup with Clapton's relations and Cream's; refuses everything else.</summary>
    private sealed class StubMusicBrainz : IMusicBrainzCatalogue
    {
        private int _asked;

        public int Asked => Volatile.Read(ref _asked);

        public bool Down { get; set; }

        public Task<MusicBrainzArtist?> GetArtistAsync(Mbid id, CancellationToken cancellationToken = default)
        {
            if (Down) throw new ProviderUnavailableException("MusicBrainz", "down");

            Interlocked.Increment(ref _asked);

            IReadOnlyList<MusicBrainzMembership> memberships =
                id == ClaptonMbid
                    ?
                    [
                        new(CreamMbid, "Cream", true, 1966, 1968, ["guitar", "vocals"]),
                        new(YardbirdsMbid, "Yardbirds", true, 1963, null, ["guitar"]),
                    ]
                : id == CreamMbid ? [new(BruceMbid, "Jack Bruce", false, 1966, 1968, ["bass"])]
                : [];

            return Task.FromResult<MusicBrainzArtist?>(new MusicBrainzArtist(
                id, "Name", null, null, null, null, null, null, null, false, [], [], [], Memberships: memberships));
        }

        public Task<MusicBrainzRecording?> GetRecordingAsync(Mbid id, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IReadOnlyList<MusicBrainzReleaseCandidate>> BrowseReleasesForRecordingAsync(Mbid recording, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IReadOnlyList<MusicBrainzReleaseMatch>> SearchReleasesAsync(string query, int limit, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IReadOnlyList<MusicBrainzReleaseGroupMatch>> SearchReleaseGroupsAsync(string query, int limit, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IReadOnlyList<MusicBrainzReleaseCandidate>> BrowseReleasesForReleaseGroupAsync(Mbid releaseGroup, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<MusicBrainzRelease?> GetReleaseAsync(Mbid id, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IReadOnlyList<Mbid>> RecordingsForIsrcAsync(string isrc, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<MusicBrainzWork?> GetWorkAsync(Mbid id, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IReadOnlyList<string>?> GetReleaseGroupGenresAsync(Mbid id, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<MusicBrainzDiscography> BrowseReleaseGroupsForArtistAsync(Mbid artist, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}
