using System.Text.Json;
using System.Xml.Linq;
using Fonoteca.Library.Browsing;
using Fonoteca.Library.Lists;
using Fonoteca.Library.Search;

namespace Fonoteca.OpenSubsonic.Tests;

public sealed class SearchTests
{
    private static readonly XNamespace Subsonic = "http://subsonic.org/restapi";

    private const string SignedIn = SurfaceUnderTest.SignedIn;

    private static readonly string[] Kinds = ["artist", "album", "song"];

    [Theory]
    [InlineData("search2", false)]
    [InlineData("search3", false)]
    [InlineData("search2", true)]
    [InlineData("search3", true)]
    public async Task EachKindIsPagedOnItsOwn(string method, bool forAll)
    {
        var library = new SampleLibrary();
        await using var surface = await SurfaceUnderTest.StartAsync(library: library);
        var arguments = forAll
            ? "query="
            : "query=bea&artistCount=1&artistOffset=2&albumCount=3&albumOffset=4&songCount=5000&songOffset=6"
              + "&musicFolderId=2";

        await surface.GetJsonAsync(method, $"{SignedIn}&{arguments}");

        var (text, scope) = forAll ? (string.Empty, MusicScope.Everything) : ("bea", new MusicScope([2]));
        var forFolderViews = method == "search2";
        Assert.Equal(
            [
                new SearchQuery(text, forAll ? 0 : 2, forAll ? 20 : 1, scope),
                new AlbumQuery(new AlbumSelection.Matching(text), scope)
                {
                    ForFolderViews = forFolderViews,
                    Offset = forAll ? 0 : 4,
                    Count = forAll ? 20 : 3,
                },
                new SearchQuery(text, forAll ? 0 : 6, forAll ? 20 : 5000, scope),
            ],
            library.Queries);
    }

    [Theory]
    [InlineData("%22%22", "")]
    [InlineData("bea*", "bea")]
    [InlineData("*", "")]
    [InlineData("a*b", "a*b")]
    [InlineData("*a", "*a")]
    public async Task TheQueryIsReadAsClientsSendIt(string sent, string text)
    {
        var library = new SampleLibrary();
        await using var surface = await SurfaceUnderTest.StartAsync(library: library);

        await surface.GetJsonAsync("search3", $"{SignedIn}&query={sent}&albumCount=0&songCount=0");

        Assert.Equal([new SearchQuery(text, 0, 20, MusicScope.Everything)], library.Queries);
    }

    [Theory]
    [InlineData("search2")]
    [InlineData("search3")]
    public async Task AKindNobodyAskedForIsNotSearched(string method)
    {
        var library = new SampleLibrary();
        await using var surface = await SurfaceUnderTest.StartAsync(library: library);

        var response = await surface.GetJsonAsync(
            method,
            $"{SignedIn}&query=x&artistCount=0&albumCount=-1&songCount=0");

        Assert.Empty(library.Queries);
        var result = response.GetProperty($"searchResult{method[^1]}");
        foreach (var kind in Kinds)
        {
            Assert.Equal(0, result.GetProperty(kind).GetArrayLength());
        }
    }

    [Theory]
    [InlineData("search2", "", 10)]
    [InlineData("search3", "", 10)]
    [InlineData("search3", "query=x&musicFolderId=9", 70)]
    public async Task ABadSearchIsRefused(string method, string arguments, int code)
    {
        await using var surface = await SurfaceUnderTest.StartAsync();

        var response = await surface.GetJsonAsync(method, $"{SignedIn}&{arguments}");

        Assert.Equal(code, response.GetProperty("error").GetProperty("code").GetInt32());
    }

    [Fact]
    public async Task Search2AnswersWithFolders()
    {
        await using var surface = await SurfaceUnderTest.StartAsync();

        var result = (await surface.GetJsonAsync("search2", $"{SignedIn}&query=")).GetProperty("searchResult2");

        Assert.Equal(["fo-1"], Ids(result.GetProperty("artist")));
        Assert.Equal(["fo-2"], Ids(result.GetProperty("album")));
        Assert.Equal(["so-1"], Ids(result.GetProperty("song")));
    }

    [Fact]
    public async Task Search3AnswersWithArtistsAndAlbums()
    {
        await using var surface = await SurfaceUnderTest.StartAsync();

        var result = (await surface.GetJsonAsync("search3", $"{SignedIn}&query=")).GetProperty("searchResult3");

        Assert.Equal(["ar-1"], Ids(result.GetProperty("artist")));
        Assert.Equal(["al-1", "al-2"], Ids(result.GetProperty("album")));
        Assert.Equal(["so-1"], Ids(result.GetProperty("song")));
    }

    [Theory]
    [InlineData("search2", "searchResult2")]
    [InlineData("search3", "searchResult3")]
    public async Task ASearchIsWrittenAsXmlToo(string method, string payload)
    {
        await using var surface = await SurfaceUnderTest.StartAsync();

        var xml = XDocument.Parse(await surface.GetAsync($"/rest/{method}?{SignedIn}&query="));

        var result = xml.Root!.Element(Subsonic + payload)!;
        Assert.All(Kinds, kind => Assert.NotEmpty(result.Elements(Subsonic + kind)));
    }

    [Fact]
    public async Task TheDeprecatedSearchIsNotServed()
    {
        await using var surface = await SurfaceUnderTest.StartAsync();

        var answer = await surface.Client.GetAsync($"/rest/search?{SignedIn}", TestContext.Current.CancellationToken);

        Assert.Equal(System.Net.HttpStatusCode.NotFound, answer.StatusCode);
    }

    private static string[] Ids(JsonElement array) =>
        array.EnumerateArray().Select(item => item.GetProperty("id").GetString()!).ToArray();
}
