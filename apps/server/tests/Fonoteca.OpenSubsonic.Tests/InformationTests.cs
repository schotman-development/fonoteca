using System.Text.Json;
using Fonoteca.Library.Browsing;
using Fonoteca.Library.Insights;
using Fonoteca.Listening.Accounts;

namespace Fonoteca.OpenSubsonic.Tests;

public sealed class InformationTests
{
    private const string SignedIn = SurfaceUnderTest.SignedIn;

    private static CancellationToken Stop => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("getArtistInfo", "artistInfo", "", "fo-9")]
    [InlineData("getArtistInfo", "artistInfo", "&includeNotPresent=true", "fo-9,-1,-1")]
    [InlineData("getArtistInfo2", "artistInfo2", "", "ar-3,ar-4")]
    [InlineData("getArtistInfo2", "artistInfo2", "&includeNotPresent=true", "ar-3,ar-4,-1")]
    public async Task EachViewNamesTheSimilarArtistsItHolds(string method, string element, string asked, string ids)
    {
        await using var surface = await SurfaceUnderTest.StartAsync();

        var info = (await surface.GetJsonAsync(method, $"{SignedIn}&id=ar-1{asked}")).GetProperty(element);

        Assert.Equal("Four of them.", info.GetProperty("biography").GetString());
        Assert.Equal("mb-artist", info.GetProperty("musicBrainzId").GetString());
        Assert.Equal("https://example.org/beatles", info.GetProperty("lastFmUrl").GetString());
        Assert.Equal(ids, string.Join(',', info.GetProperty("similarArtist").EnumerateArray()
            .Select(artist => artist.GetProperty("id").GetString())));
    }

    [Theory]
    [InlineData("getArtistInfo", "", 20, false)]
    [InlineData("getArtistInfo2", "&count=3&includeNotPresent=true", 3, true)]
    [InlineData("getArtistInfo2", "&count=-1", 0, false)]
    [InlineData("getArtistInfo", "&count=9999", 500, false)]
    public async Task TheLibraryIsAskedForWhatTheClientWants(
        string method,
        string asked,
        int count,
        bool includesNotPresent)
    {
        var insights = new SampleInsights();
        await using var surface = await SurfaceUnderTest.StartAsync(insights: insights);

        await surface.GetJsonAsync(method, $"{SignedIn}&id=ar-1{asked}");

        var query = Assert.IsType<SimilarArtistQuery>(Assert.Single(insights.Queries));
        Assert.Equal((count, includesNotPresent), (query.Count, query.IncludesNotPresent));
    }

    [Fact]
    public async Task AnArtistNothingIsKnownAboutHasAnEmptyElement()
    {
        await using var surface = await SurfaceUnderTest.StartAsync();

        var answer = await surface.GetJsonAsync("getArtistInfo2", $"{SignedIn}&id=ar-bare");

        var info = answer.GetProperty("artistInfo2");
        Assert.False(info.TryGetProperty("biography", out _));
        Assert.False(info.TryGetProperty("smallImageUrl", out _));
    }

    [Theory]
    [InlineData("getAlbumInfo")]
    [InlineData("getAlbumInfo2")]
    public async Task AnAlbumHasItsNotes(string method)
    {
        await using var surface = await SurfaceUnderTest.StartAsync();

        var info = (await surface.GetJsonAsync(method, $"{SignedIn}&id=al-1")).GetProperty("albumInfo");

        Assert.Equal("Seventh.", info.GetProperty("notes").GetString());
        Assert.Equal("mb-album", info.GetProperty("musicBrainzId").GetString());
        Assert.Equal("https://example.org/revolver", info.GetProperty("lastFmUrl").GetString());
    }

    [Theory]
    [InlineData("smallImageUrl", 300)]
    [InlineData("mediumImageUrl", 600)]
    [InlineData("largeImageUrl", 1200)]
    public async Task AnImageUrlShowsTheCoverWithoutSigningIn(string field, int pixels)
    {
        var media = new SampleMedia();
        await using var surface = await SurfaceUnderTest.StartAsync(media: media);

        var url = await ImageUrlAsync(surface, field);

        Assert.StartsWith("http://localhost/rest/coverLink.view?", url, StringComparison.Ordinal);
        Assert.DoesNotContain(SurfaceUnderTest.Password, url, StringComparison.Ordinal);
        using var answer = await surface.Client.GetAsync(new Uri(url), Stop);
        Assert.Equal(SampleMedia.Picture, await answer.Content.ReadAsByteArrayAsync(Stop));
        Assert.Equal("image/png", answer.Content.Headers.ContentType?.MediaType);
        Assert.Equal("nosniff", Assert.Single(answer.Headers.GetValues("X-Content-Type-Options")));
        Assert.Equal(pixels, Assert.Single(media.AskedSizes));
    }

    [Theory]
    [InlineData("id=al-1", "id=al-2")]
    [InlineData("size=300", "size=4000")]
    [InlineData("user=joe", "user=boss")]
    [InlineData("expires=", "expires=9")]
    public async Task AChangedImageUrlIsRefused(string from, string to)
    {
        await using var surface = await SurfaceUnderTest.StartAsync();
        var url = await ImageUrlAsync(surface, "smallImageUrl");

        var body = await surface.GetAsync(url.Replace(from, to, StringComparison.Ordinal) + "&f=json");

        Assert.Equal(50, ErrorCode(body));
    }

    [Fact]
    public async Task AnImageUrlHoldsToTheAccountAsItIsWhenFollowed()
    {
        var users = new SampleAccounts();
        var media = new SampleMedia { LivesInFirstRoot = true };
        await using var surface = await SurfaceUnderTest.StartAsync(users: users, media: media);
        var url = await ImageUrlAsync(surface, "smallImageUrl");

        users.With(SurfaceUnderTest.Username, account => account with { MusicRootIds = [2] });
        Assert.Equal(70, ErrorCode(await surface.GetAsync(url + "&f=json")));

        users.All.RemoveAll(account => account.Username == SurfaceUnderTest.Username);
        Assert.Equal(50, ErrorCode(await surface.GetAsync(url + "&f=json")));
    }

    [Theory]
    [InlineData("getSimilarSongs", "similarSongs")]
    [InlineData("getSimilarSongs2", "similarSongs2")]
    public async Task SimilarSongsAreSongs(string method, string element)
    {
        var insights = new SampleInsights();
        await using var surface = await SurfaceUnderTest.StartAsync(insights: insights);

        var songs = (await surface.GetJsonAsync(method, $"{SignedIn}&id=ar-1")).GetProperty(element);

        Assert.Equal("so-1", Assert.Single(songs.GetProperty("song").EnumerateArray()).GetProperty("id").GetString());
        Assert.Equal(50, Assert.Single(insights.Queries));
    }

    private static SampleListening Played(int taxman, int loose) => new()
    {
        Tallies = new()
        {
            ["so-1"] = new(taxman, SampleListening.Now),
            ["so-2"] = new(loose, SampleListening.Now),
        },
    };

    [Fact]
    public async Task TopSongsAreTheOnesTheCallerPlayedMost()
    {
        await using var surface = await SurfaceUnderTest.StartAsync(listening: Played(taxman: 3, loose: 5));

        var songs = (await surface.GetJsonAsync("getTopSongs", $"{SignedIn}&artist=The+Beatles&id="))
            .GetProperty("topSongs").GetProperty("song");

        Assert.Equal(["so-2", "so-1"], songs.EnumerateArray().Select(song => song.GetProperty("id").GetString()));
    }

    [Fact]
    public async Task TopSongsStopAtTheCount()
    {
        await using var surface = await SurfaceUnderTest.StartAsync(listening: Played(taxman: 3, loose: 5));

        var songs = (await surface.GetJsonAsync("getTopSongs", $"{SignedIn}&artist=The+Beatles&count=1"))
            .GetProperty("topSongs").GetProperty("song");

        Assert.Equal("so-2", Assert.Single(songs.EnumerateArray()).GetProperty("id").GetString());
    }

    [Fact]
    public async Task ASongTheCallerNeverPlayedIsNotATopSong()
    {
        await using var surface = await SurfaceUnderTest.StartAsync();

        var songs = (await surface.GetJsonAsync("getTopSongs", $"{SignedIn}&id=ar-1")).GetProperty("topSongs");

        Assert.Equal(0, songs.TryGetProperty("song", out var listed) ? listed.GetArrayLength() : 0);
    }

    [Theory]
    [InlineData("id=ar-1", 2)]
    [InlineData("id=ar-1&artist=Wings", 2)]
    [InlineData("id=ar-9&artist=The+Beatles", 0)]
    public async Task TopSongsAreAskedByIdFirst(string query, int found)
    {
        await using var surface = await SurfaceUnderTest.StartAsync(listening: Played(taxman: 1, loose: 1));

        var songs = (await surface.GetJsonAsync("getTopSongs", $"{SignedIn}&{query}")).GetProperty("topSongs");

        Assert.Equal(found, songs.TryGetProperty("song", out var listed) ? listed.GetArrayLength() : 0);
    }

    [Theory]
    [InlineData("getArtistInfo", "", 10)]
    [InlineData("getArtistInfo2", "id=nobody", 70)]
    [InlineData("getArtistInfo", "id=ar-1&includeNotPresent=yes", 0)]
    [InlineData("getAlbumInfo", "", 10)]
    [InlineData("getAlbumInfo2", "id=nothing", 70)]
    [InlineData("getSimilarSongs", "", 10)]
    [InlineData("getSimilarSongs2", "id=nobody", 70)]
    [InlineData("getTopSongs", "id=", 10)]
    public async Task WhatCannotBeAnsweredIsRefused(string method, string query, int code)
    {
        await using var surface = await SurfaceUnderTest.StartAsync();

        var answer = await surface.GetJsonAsync(method, $"{SignedIn}&{query}");

        Assert.Equal(code, answer.GetProperty("error").GetProperty("code").GetInt32());
    }

    [Theory]
    [InlineData("getArtistInfo", "artistInfo")]
    [InlineData("getArtistInfo2", "artistInfo2")]
    public async Task InXmlTheSimilarArtistsAreElements(string method, string element)
    {
        await using var surface = await SurfaceUnderTest.StartAsync();

        var body = await surface.GetAsync($"/rest/{method}?{SignedIn}&id=ar-1");

        Assert.Contains($"<{element}>", body, StringComparison.Ordinal);
        Assert.Contains("<biography>Four of them.</biography>", body, StringComparison.Ordinal);
        Assert.Contains("<similarArtist id=", body, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("getArtistInfo", "id=ar-1")]
    [InlineData("getAlbumInfo", "id=al-1")]
    [InlineData("getSimilarSongs", "id=ar-1")]
    public async Task TheLibraryIsAskedWithinTheCallersFolders(string method, string query)
    {
        var users = new SampleAccounts().With(SurfaceUnderTest.Username, account => account with { MusicRootIds = [2] });
        var insights = new SampleInsights();
        await using var surface = await SurfaceUnderTest.StartAsync(users: users, insights: insights);

        await surface.GetJsonAsync(method, $"{SignedIn}&{query}");

        Assert.Equal(new MusicScope([2]), Assert.Single(insights.AskedScopes));
    }

    [Fact]
    public async Task TopSongsAreAskedWithinTheCallersFolders()
    {
        var users = new SampleAccounts().With(SurfaceUnderTest.Username, account => account with { MusicRootIds = [2] });
        var library = new SampleLibrary();
        await using var surface = await SurfaceUnderTest.StartAsync(users: users, library: library);

        await surface.GetJsonAsync("getTopSongs", $"{SignedIn}&id=ar-1");

        Assert.All(library.AskedScopes, scope => Assert.Equal(new MusicScope([2]), scope));
        Assert.NotEmpty(library.AskedScopes);
    }

    [Theory]
    [InlineData("getSimilarSongs", "id=ar-1&count=9999", 500)]
    public async Task SongCountsAreBounded(string method, string query, int count)
    {
        var insights = new SampleInsights();
        await using var surface = await SurfaceUnderTest.StartAsync(insights: insights);

        await surface.GetJsonAsync(method, $"{SignedIn}&{query}");

        var asked = Assert.Single(insights.Queries);
        Assert.Equal(count, asked is ValueTuple<string, int> top ? top.Item2 : (int)asked);
    }

    [Fact]
    public async Task AnImageUrlIsUnderTheAddressTheRequestNamed()
    {
        await using var surface = await SurfaceUnderTest.StartAsync();

        var body = await surface.GetAsync(
            $"https://music.example:8443/rest/getAlbumInfo2?{SignedIn}&id=al-1&f=json");

        Assert.Contains("https://music.example:8443/rest/coverLink.view?", body, StringComparison.Ordinal);
    }

    private static async Task<string> ImageUrlAsync(SurfaceUnderTest surface, string field) =>
        (await surface.GetJsonAsync("getAlbumInfo2", $"{SignedIn}&id=al-1"))
            .GetProperty("albumInfo")
            .GetProperty(field)
            .GetString()!;

    private static int ErrorCode(string body) => JsonDocument.Parse(body)
        .RootElement.GetProperty("subsonic-response").GetProperty("error").GetProperty("code").GetInt32();
}
