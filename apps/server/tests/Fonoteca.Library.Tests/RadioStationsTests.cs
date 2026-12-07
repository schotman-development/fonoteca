using Fonoteca.Library.Browsing;
using Fonoteca.Library.Radio;
using Fonoteca.Library.Retrieval;

namespace Fonoteca.Library.Tests;

public sealed class RadioStationsTests(Postgres postgres)
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task StationsLiveAsFilesBesideTheMusicAndSurviveARestart()
    {
        await using var library = await TestLibrary.CreateAsync(postgres);
        var stations = library.Get<IRadioStations>();

        await stations.AddAsync(new("Jazz", "http://radio.example/jazz", "https://jazz.example"), Cancel);
        await stations.AddAsync(new("dream", "https://radio.example/dream", null), Cancel);

        var listed = await stations.GetAllAsync(Cancel);
        Assert.Equal(["dream", "Jazz"], listed.Select(station => station.Details.Name));
        Assert.Equal(2, Directory.GetFiles(Path.Combine(library.Root(1), "Radio"), "*.xspf").Length);

        var jazz = listed[1];
        Assert.True(await stations.UpdateAsync(jazz.Id, new("Jazz FM", "http://radio.example/fm", null), Cancel));
        Assert.Equal(
            new RadioStationDetails("Jazz FM", "http://radio.example/fm", null),
            Assert.Single(await new XspfRadioStations(Path.Combine(library.Root(1), "Radio")).GetAllAsync(Cancel),
                station => station.Id == jazz.Id).Details);

        Assert.True(await stations.DeleteAsync(jazz.Id, Cancel));
        Assert.False(await stations.DeleteAsync(jazz.Id, Cancel));
        Assert.False(await stations.UpdateAsync(jazz.Id, jazz.Details, Cancel));
        Assert.Single(await stations.GetAllAsync(Cancel));
    }

    [Fact]
    public async Task AStationsLogoIsThePngBesideItsFile()
    {
        await using var library = await TestLibrary.CreateAsync(postgres);
        var stations = library.Get<IRadioStations>();
        var media = library.Get<IMediaFiles>();
        await stations.AddAsync(new("Jazz", "http://radio.example/jazz", null), Cancel);
        await stations.AddAsync(new("Dream", "http://radio.example/dream", null), Cancel);
        var folder = Path.Combine(library.Root(1), "Radio");
        var jazzFile = Directory.GetFiles(folder, "*.xspf").Select(Path.GetFileNameWithoutExtension).Order().First()!;
        var jazz = "ir-" + jazzFile;
        await File.WriteAllBytesAsync(Path.Combine(folder, jazzFile + ".png"), [0x89, 0x50, 0x4E, 0x47, 1, 2, 3], Cancel);

        var listed = await stations.GetAllAsync(Cancel);
        Assert.Equal([jazz], listed.Where(station => station.CoverId is not null).Select(station => station.CoverId));
        Assert.Equal("image/png", (await media.FindCoverAsync(jazz, null, MusicScope.Everything, Cancel))!.ContentType);
        Assert.Null(await media.FindCoverAsync("ir-../../x", null, MusicScope.Everything, Cancel));
        Assert.Null(await media.FindCoverAsync("ir-missing", null, MusicScope.Everything, Cancel));

        var station = listed.Single(each => each.Id == jazz);
        Assert.True(await stations.UpdateAsync(jazz, station.Details with { Name = "Renamed" }, Cancel));
        Assert.Equal(jazz, Assert.Single(await stations.GetAllAsync(Cancel), each => each.Details.Name == "Renamed").CoverId);

        Assert.True(await stations.DeleteAsync(jazz, Cancel));
        Assert.False(File.Exists(Path.Combine(folder, jazzFile + ".png")));
    }

    [Theory]
    [InlineData("ir-../../outside")]
    [InlineData("ir-.hidden")]
    [InlineData("ir-")]
    [InlineData("jazz")]
    public async Task AnIdThatIsNotAStationsFileNameTouchesNothing(string id)
    {
        await using var library = await TestLibrary.CreateAsync(postgres);
        var stations = library.Get<IRadioStations>();
        await File.WriteAllTextAsync(Path.Combine(library.Root(1), "outside.xspf"), "x", Cancel);

        Assert.False(await stations.DeleteAsync(id, Cancel));
        Assert.False(await stations.UpdateAsync(id, new("A", "http://a.example", null), Cancel));
        Assert.True(File.Exists(Path.Combine(library.Root(1), "outside.xspf")));
    }

    [Fact]
    public async Task AFileSomebodyBrokeIsLeftOutOfTheList()
    {
        await using var library = await TestLibrary.CreateAsync(postgres);
        var stations = library.Get<IRadioStations>();
        await stations.AddAsync(new("Jazz", "http://radio.example/jazz", null), Cancel);
        var folder = Path.Combine(library.Root(1), "Radio");
        await File.WriteAllTextAsync(Path.Combine(folder, "broken.xspf"), "<playlist", Cancel);
        await File.WriteAllTextAsync(
            Path.Combine(folder, "script.xspf"),
            """<playlist xmlns="http://xspf.org/ns/0/"><trackList><track><title>X</title><location>javascript:alert(1)</location></track></trackList></playlist>""",
            Cancel);

        Assert.Equal("Jazz", Assert.Single(await stations.GetAllAsync(Cancel)).Details.Name);
    }
}
