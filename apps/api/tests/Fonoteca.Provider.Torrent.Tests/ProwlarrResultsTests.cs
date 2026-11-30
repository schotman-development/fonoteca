namespace Fonoteca.Provider.Torrent.Tests;

public sealed class ProwlarrResultsTests
{
    private const string Hash = "0123456789abcdef0123456789abcdef01234567";

    [Theory]
    [InlineData("\"seeders\":null")]
    [InlineData("\"seeders\":\"5\"")]
    [InlineData("\"size\":{}")]
    [InlineData("\"size\":true")]
    public void AWrongTypedNumberNeverThrowsAndNeverTakesTheGoodResultsDown(string odd)
    {
        var json = $$"""[{"title":"A - B (2020) [FLAC]","protocol":"torrent","infoHash":"{{Hash}}",{{odd}}},{"title":"C - D","protocol":"torrent","infoHash":"{{Hash.Replace('0', '1')}}","seeders":3}]""";

        var results = ProwlarrIndexer.Results(json, minSeeders: 1);

        Assert.Equal(Hash.Replace('0', '1'), Assert.Single(results).InfoHash);
    }

    [Fact]
    public void AMagnetNamingAnotherTorrentIsDropped()
    {
        var json = $$"""[{"title":"A - B","protocol":"torrent","infoHash":"{{Hash}}","seeders":3,"magnetUrl":"magnet:?xt=urn:btih:{{Hash.Replace('0', '2')}}"}]""";

        Assert.Null(Assert.Single(ProwlarrIndexer.Results(json, 1)).MagnetUrl);
    }

    [Fact]
    public void AMagnetWithAnotherLineInItIsDropped()
    {
        var json = $$"""[{"title":"A - B","protocol":"torrent","infoHash":"{{Hash}}","seeders":3,"magnetUrl":"magnet:?xt=urn:btih:{{Hash}}\nhttp://169.254.169.254/"}]""";

        Assert.Null(Assert.Single(ProwlarrIndexer.Results(json, 1)).MagnetUrl);
    }
}
