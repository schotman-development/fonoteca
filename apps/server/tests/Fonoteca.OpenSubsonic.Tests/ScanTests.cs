using Fonoteca.Listening.Accounts;
using static Fonoteca.OpenSubsonic.Tests.SurfaceUnderTest;

namespace Fonoteca.OpenSubsonic.Tests;

/// <summary>Media library scanning.</summary>
public sealed class ScanTests
{
    [Fact]
    public async Task TheStatusSaysWhetherAScanRunsAndHowManySongs()
    {
        var scan = new SampleScan();
        await using var surface = await StartAsync(scan: scan);

        var status = (await surface.GetJsonAsync("getScanStatus", SignedIn)).GetProperty("scanStatus");

        Assert.Equal("""{"scanning":false,"count":5}""", status.GetRawText());
        Assert.Equal(0, scan.Starts);
        Assert.Contains(
            "<scanStatus scanning=\"false\" count=\"5\"",
            await surface.GetAsync($"/rest/getScanStatus.view?{SignedIn}"),
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task StartingAnswersWithTheStatusOfTheRunningScan()
    {
        var scan = new SampleScan();
        await using var surface = await StartAsync(scan: scan);

        var status = (await surface.GetJsonAsync("startScan", SignedIn)).GetProperty("scanStatus");

        Assert.Equal("""{"scanning":true,"count":5}""", status.GetRawText());
        Assert.Equal(1, scan.Starts);
    }

    [Theory]
    [InlineData(AccountRoles.Settings, true)]
    [InlineData(AccountRoles.Admin, true)]
    [InlineData(AccountRoles.Stream | AccountRoles.Download | AccountRoles.Upload, false)]
    public async Task StartingTakesTheSettingsRoleOrAnAdmin(AccountRoles roles, bool isAllowed)
    {
        var scan = new SampleScan();
        var users = new SampleAccounts().With(Username, account => account with { Roles = roles });
        await using var surface = await StartAsync(users: users, scan: scan);

        var response = await surface.GetJsonAsync("startScan", SignedIn);

        Assert.Equal(isAllowed ? 1 : 0, scan.Starts);
        if (!isAllowed)
        {
            Assert.Equal(50, response.GetProperty("error").GetProperty("code").GetInt32());
        }

        Assert.Equal("ok", (await surface.GetJsonAsync("getScanStatus", SignedIn)).GetProperty("status").GetString());
    }

    [Fact]
    public async Task OnlyTheSongsTheCallerMaySeeAreCounted()
    {
        var users = new SampleAccounts().With(Username, account => account with { MusicRootIds = [2] });
        await using var surface = await StartAsync(users: users, scan: new SampleScan());

        foreach (var method in new[] { "getScanStatus", "startScan" })
        {
            var response = await surface.GetJsonAsync(method, SignedIn);
            Assert.Equal(3, response.GetProperty("scanStatus").GetProperty("count").GetInt32());
        }
    }
}
