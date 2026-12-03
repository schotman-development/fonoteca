using System.Text.Json;
using Fonoteca.Library.Radio;
using Fonoteca.Listening.Accounts;
using static Fonoteca.OpenSubsonic.Tests.SurfaceUnderTest;

namespace Fonoteca.OpenSubsonic.Tests;

/// <summary>Internet radio.</summary>
public sealed class RadioTests
{
    private const string Station = "name=Jazz&streamUrl=http://radio.example/jazz";

    private static SampleAccounts AdminUsers() =>
        new SampleAccounts().With(Username, account => account with { Roles = AccountRoles.Admin });

    private static int ErrorCode(JsonElement response) =>
        response.GetProperty("error").GetProperty("code").GetInt32();

    [Fact]
    public async Task EverybodyListsTheStations()
    {
        var users = new SampleAccounts().With(Username, account => account with { MusicRootIds = [2] });
        await using var surface = await StartAsync(users: users, radio: new SampleRadio());

        var stations = (await surface.GetJsonAsync("getInternetRadioStations", SignedIn))
            .GetProperty("internetRadioStations");

        Assert.Equal(
            """{"internetRadioStation":[{"id":"ir-1","name":"Dream","streamUrl":"http://radio.example/dream","homePageUrl":"https://dream.example/","coverArt":"ir-1"},{"id":"ir-2","name":"Trance","streamUrl":"https://radio.example/trance"}]}""",
            stations.GetRawText());
        Assert.Contains(
            "<internetRadioStation id=\"ir-2\" name=\"Trance\" streamUrl=\"https://radio.example/trance\" />",
            await surface.GetAsync($"/rest/getInternetRadioStations.view?{SignedIn}"),
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnAdminAddsChangesAndDeletesAStation()
    {
        var radio = new SampleRadio();
        await using var surface = await StartAsync(users: AdminUsers(), radio: radio);

        await surface.GetJsonAsync("createInternetRadioStation", $"{SignedIn}&{Station}&homepageUrl=https://jazz.example");
        Assert.Equal(
            new RadioStationDetails("Jazz", "http://radio.example/jazz", "https://jazz.example"),
            radio.Stations[^1].Details);

        await surface.GetJsonAsync("updateInternetRadioStation", $"{SignedIn}&id=ir-1&{Station}&homepageUrl=");
        Assert.Equal(new RadioStationDetails("Jazz", "http://radio.example/jazz", null), radio.Stations[0].Details);

        var deleted = await surface.GetJsonAsync("deleteInternetRadioStation", $"{SignedIn}&id=ir-2");
        Assert.Equal("ok", deleted.GetProperty("status").GetString());
        Assert.Equal(["ir-1", "ir-3"], radio.Stations.Select(station => station.Id));
    }

    [Theory]
    [InlineData("createInternetRadioStation", Station)]
    [InlineData("updateInternetRadioStation", "id=ir-1&" + Station)]
    [InlineData("createInternetRadioStation", "streamUrl=javascript:alert(1)")]
    [InlineData("deleteInternetRadioStation", "id=ir-1")]
    public async Task ChangingStationsTakesAnAdmin(string method, string query)
    {
        var radio = new SampleRadio();
        var before = radio.Stations.ToList();
        var users = new SampleAccounts().With(Username, account => account with { Roles = ~AccountRoles.Admin });
        await using var surface = await StartAsync(users: users, radio: radio);

        Assert.Equal(50, ErrorCode(await surface.GetJsonAsync(method, $"{SignedIn}&{query}")));
        Assert.Equal(before, radio.Stations);
    }

    [Theory]
    [InlineData("createInternetRadioStation", "streamUrl=http://a.example", 10)]
    [InlineData("createInternetRadioStation", "name=A", 10)]
    [InlineData("createInternetRadioStation", "name=A&streamUrl=javascript:alert(1)", 0)]
    [InlineData("createInternetRadioStation", "name=A&streamUrl=file:///etc/passwd", 0)]
    [InlineData("createInternetRadioStation", "name=A&streamUrl=/etc/passwd", 0)]
    [InlineData("createInternetRadioStation", "name=A&streamUrl=radio.example", 0)]
    [InlineData("createInternetRadioStation", Station + "&homepageUrl=javascript:alert(1)", 0)]
    [InlineData("createInternetRadioStation", "name=A&streamUrl=%20http://a.example", 0)]
    [InlineData("createInternetRadioStation", "name=A&streamUrl=http://a.example/a%0Ab", 0)]
    [InlineData("createInternetRadioStation", "name=A&streamUrl=http://a.example/%00", 0)]
    [InlineData("createInternetRadioStation", "name=A&streamUrl=http://%E2%80%8B/", 0)]
    [InlineData("createInternetRadioStation", "name=A&streamUrl=http://a.example/%F3%A0%80%81", 0)]
    [InlineData("updateInternetRadioStation", Station, 10)]
    [InlineData("updateInternetRadioStation", "id=ir-1&name=A&streamUrl=ftp://a.example", 0)]
    [InlineData("updateInternetRadioStation", "id=ir-9&" + Station, 70)]
    [InlineData("deleteInternetRadioStation", "", 10)]
    [InlineData("deleteInternetRadioStation", "id=ir-9", 70)]
    public async Task ARefusedCallChangesNothing(string method, string query, int code)
    {
        var radio = new SampleRadio();
        var before = radio.Stations.ToList();
        await using var surface = await StartAsync(users: AdminUsers(), radio: radio);

        Assert.Equal(code, ErrorCode(await surface.GetJsonAsync(method, $"{SignedIn}&{query}")));
        Assert.Equal(before, radio.Stations);
    }
}
