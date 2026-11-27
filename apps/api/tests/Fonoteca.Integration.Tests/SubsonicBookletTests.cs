using System.Net;
using System.Text;
using System.Text.Json;
using Fonoteca.Data;
using Fonoteca.Domain.Catalogue;
using Fonoteca.Fixtures;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Fonoteca.Integration.Tests;

/// <summary>
/// <c>fonotecaBooklets</c>: the PDFs and scans beside an album's music, and a
/// PDF's pages drawn as pictures. Needs poppler's <c>pdftoppm</c> and
/// <c>pdfinfo</c> on the PATH, as <c>env.sh</c> puts them.
/// </summary>
[Collection(nameof(PostgresCollection))]
public sealed class SubsonicBookletTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string Credentials = "u=me&p=a-test-passphrase&v=1.16.1&c=test";
    private const string Album = "Somebody/Booklet Album";

    private static readonly byte[] JpegMagic = [0xFF, 0xD8, 0xFF];

    private string _root = string.Empty;
    private string _albumId = string.Empty;
    private WebApplicationFactory<Program>? _factory;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        var connectionString = await postgres.CreateDatabaseAsync(Token);
        _root = Directory.CreateTempSubdirectory("fonoteca-booklets-").FullName;

        var disc = Path.Combine(_root, Album, "CD 1");
        Directory.CreateDirectory(disc);
        await File.WriteAllTextAsync(Path.Combine(disc, "01 Song.flac"), new string('x', 64), Token);
        await File.WriteAllTextAsync(Path.Combine(_root, Album, "booklet.pdf"), TwoPagePdf, Token);
        await File.WriteAllTextAsync(Path.Combine(_root, Album, "booklet-10.jpg"), "jpeg", Token);
        await File.WriteAllTextAsync(Path.Combine(_root, Album, "booklet-2.jpg"), "jpeg", Token);
        await File.WriteAllTextAsync(Path.Combine(_root, Album, "cover.jpg"), "sleeve", Token);
        await File.WriteAllTextAsync(Path.Combine(_root, "Somebody", "elsewhere.pdf"), TwoPagePdf, Token);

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

        var group = new ReleaseGroup { Id = ReleaseGroupId.New(), Title = "Booklet Album" };
        var recording = new Recording { Id = RecordingId.New(), Title = "Song" };

        db.ReleaseGroups.Add(group);
        db.Recordings.Add(recording);
        db.MediaFiles.Add(new MediaFile
        {
            Id = MediaFileId.New(),
            Path = $"{Album}/CD 1/01 Song.flac",
            SizeBytes = 64,
            LastModifiedUtc = DateTimeOffset.UnixEpoch,
            RecordingId = recording.Id,
            ReleaseGroupId = group.Id,
        });

        await db.SaveChangesAsync(Token);

        _albumId = "al-" + group.Id.Value.ToString("N");
    }

    public async ValueTask DisposeAsync()
    {
        if (_factory is not null) await _factory.DisposeAsync();

        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public async Task TheExtensionIsAdvertised()
    {
        var response = await JsonAsync("getOpenSubsonicExtensions");

        var booklets = response.GetProperty("openSubsonicExtensions").EnumerateArray()
            .Single(extension => extension.GetProperty("name").GetString() == "fonotecaBooklets");

        Assert.Equal([1], booklets.GetProperty("versions").EnumerateArray().Select(version => version.GetInt32()));
    }

    [Fact]
    public async Task AnAlbumListsItsBookletsInReadingOrderWithoutItsSleeve()
    {
        var items = (await JsonAsync("getAlbumBooklets", ("id", _albumId))).GetProperty("albumBooklets").GetProperty("item").EnumerateArray().ToList();

        Assert.Equal(["booklet-2", "booklet-10", "booklet"], items.Select(item => item.GetProperty("name").GetString()));
        Assert.Equal(["artwork", "artwork", "booklet"], items.Select(item => item.GetProperty("kind").GetString()));

        var pdf = items[2];

        Assert.Equal("application/pdf", pdf.GetProperty("contentType").GetString());
        Assert.Equal(2, pdf.GetProperty("pages").GetInt32());
        Assert.Equal(new FileInfo(Path.Combine(_root, Album, "booklet.pdf")).Length, pdf.GetProperty("size").GetInt64());
        Assert.False(items[0].TryGetProperty("pages", out _));
    }

    [Fact]
    public async Task AnAlbumWithNoneAnswersAnEmptyList()
    {
        File.Delete(Path.Combine(_root, Album, "booklet.pdf"));
        File.Delete(Path.Combine(_root, Album, "booklet-10.jpg"));
        File.Delete(Path.Combine(_root, Album, "booklet-2.jpg"));

        var response = await JsonAsync("getAlbumBooklets", ("id", _albumId));

        Assert.Equal("ok", response.GetProperty("status").GetString());
        Assert.Empty(response.GetProperty("albumBooklets").GetProperty("item").EnumerateArray());
    }

    [Fact]
    public async Task APageIsAJpegAndAPageBeyondTheEndIsRefused()
    {
        var id = await PdfIdAsync();

        var (status, type, bytes) = await BytesAsync("getBookletPage", ("id", id), ("page", "2"), ("size", "300"));

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal("image/jpeg", type);
        Assert.Equal(JpegMagic, bytes[..3]);

        var beyond = await JsonAsync("getBookletPage", ("id", id), ("page", "3"));

        Assert.Equal("failed", beyond.GetProperty("status").GetString());
        Assert.Equal(70, beyond.GetProperty("error").GetProperty("code").GetInt32());
    }

    [Fact]
    public async Task TheFileComesBackAsItIsWithItsOwnType()
    {
        var (status, type, bytes) = await BytesAsync("getBookletFile", ("id", await PdfIdAsync()));

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal("application/pdf", type);
        Assert.Equal(Encoding.ASCII.GetBytes(TwoPagePdf), bytes);
    }

    [Fact]
    public async Task ABookletInADiscFolderIsListedAndServedToo()
    {
        await File.WriteAllTextAsync(Path.Combine(_root, Album, "CD 1", "libretto.pdf"), TwoPagePdf, Token);

        var listed = (await JsonAsync("getAlbumBooklets", ("id", _albumId))).GetProperty("albumBooklets").GetProperty("item").EnumerateArray()
            .Single(item => item.GetProperty("kind").GetString() == "libretto");

        var (status, type, _) = await BytesAsync("getBookletFile", ("id", listed.GetProperty("id").GetString()!));

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal("application/pdf", type);
    }

    [Theory]
    [InlineData("Somebody/Booklet Album/CD 1/01 Song.flac")]
    [InlineData("Somebody/elsewhere.pdf")]
    [InlineData("Somebody/Booklet Album/../../../etc/passwd")]
    [InlineData("Somebody/Booklet Album/../elsewhere.pdf")]
    [InlineData("Somebody/Booklet Album/gone.pdf")]
    public async Task AnIdNamesNothingButABookletBesideMusicTheCatalogueHolds(string path)
    {
        var id = "bk-" + Convert.ToBase64String(Encoding.UTF8.GetBytes(path)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

        foreach (var method in new[] { "getBookletFile", "getBookletPage" })
        {
            var response = await JsonAsync(method, ("id", id));

            Assert.Equal("failed", response.GetProperty("status").GetString());
            Assert.Equal(70, response.GetProperty("error").GetProperty("code").GetInt32());
        }
    }

    private async Task<string> PdfIdAsync() =>
        (await JsonAsync("getAlbumBooklets", ("id", _albumId))).GetProperty("albumBooklets").GetProperty("item").EnumerateArray()
            .Single(item => item.GetProperty("contentType").GetString() == "application/pdf").GetProperty("id").GetString()!;

    private async Task<JsonElement> JsonAsync(string method, params (string Name, string Value)[] parameters)
    {
        var (status, _, bytes) = await BytesAsync(method, parameters);

        Assert.Equal(HttpStatusCode.OK, status);

        return JsonDocument.Parse(bytes).RootElement.GetProperty("subsonic-response").Clone();
    }

    private async Task<(HttpStatusCode Status, string? Type, byte[] Bytes)> BytesAsync(string method, params (string Name, string Value)[] parameters)
    {
        using var client = _factory!.CreateClient();

        var query = string.Concat(parameters.Select(parameter => $"&{parameter.Name}={Uri.EscapeDataString(parameter.Value)}"));

        using var response = await client.GetAsync(new Uri($"/rest/{method}.view?{Credentials}&f=json{query}", UriKind.Relative), Token);

        return (response.StatusCode, response.Content.Headers.ContentType?.MediaType, await response.Content.ReadAsByteArrayAsync(Token));
    }

    private const string TwoPagePdf = """
        %PDF-1.4
        1 0 obj<</Type/Catalog/Pages 2 0 R>>endobj
        2 0 obj<</Type/Pages/Kids[3 0 R 4 0 R]/Count 2>>endobj
        3 0 obj<</Type/Page/Parent 2 0 R/MediaBox[0 0 200 300]>>endobj
        4 0 obj<</Type/Page/Parent 2 0 R/MediaBox[0 0 200 300]>>endobj
        trailer<</Root 1 0 R/Size 5>>
        """;
}
