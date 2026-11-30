using System.Text;

namespace Fonoteca.Provider.Torrent.Tests;

public sealed class BencodeTests
{
    private static byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text);

    [Fact]
    public void AMultiFileTorrentListsItsFilesUnderItsFolder()
    {
        var torrent = Bytes("d4:infod5:filesld6:lengthi100e4:pathl3:CD19:01 a.flaceed6:lengthi5e4:pathl9:cover.jpgeee4:name5:Albumee");

        var files = Bencode.Files(torrent);

        Assert.Equal(["Album/CD1/01 a.flac", "Album/cover.jpg"], files!.Select(file => file.Name));
        Assert.Equal([100L, 5L], files!.Select(file => file.SizeBytes));
    }

    [Fact]
    public void TheInfoHashIsTheShaOfTheInfoDictionaryAsStored()
    {
        Assert.Equal("afb82a476bdb40c7200ae69347892e34de412f93", Bencode.InfoHash(Bytes("d8:announce3:url4:infod6:lengthi7e4:name6:a.flaceee")));
        Assert.Null(Bencode.InfoHash(Bytes("d8:announce3:urle")));
        Assert.Null(Bencode.InfoHash(Bytes("garbage")));
    }

    [Theory]
    [InlineData("d4:infod6:lengthi-1e4:name6:a.flaceee")]
    [InlineData("d4:infod6:lengthi9223372036854775807e4:name6:a.flaceee")]
    [InlineData("d4:infod5:filesld6:lengthi-5e4:pathl1:aeee4:name1:xee")]
    public void ALengthNoFileCanHaveRefusesTheWholeList(string torrent) => Assert.Null(Bencode.Files(Bytes(torrent)));

    [Fact]
    public void ATorrentWithTwoInfoDictionariesListsNoFiles()
    {
        var torrent = Bytes("d4:infod6:lengthi7e4:name1:ae4:infod6:lengthi8e4:name1:bee");

        Assert.Null(Bencode.Files(torrent));
    }

    [Fact]
    public void ASingleFileTorrentIsItsOwnName()
    {
        var files = Bencode.Files(Bytes("d4:infod6:lengthi7e4:name6:a.flaceee"));

        Assert.Equal("a.flac", Assert.Single(files!).Name);
    }

    [Theory]
    [InlineData("")]
    [InlineData("hello")]
    [InlineData("d4:infod")]
    [InlineData("d4:infod4:name1:ae")]
    [InlineData("d4:infod6:lengthi99999999999999999999e4:name1:aee")]
    [InlineData("d4:infod5:filesld6:lengthi1e4:pathleeee4:name1:aee")]
    [InlineData("99999999:abc")]
    [InlineData("i-e")]
    public void AnythingThatIsNotATorrentIsNoListAndNotAnException(string text)
    {
        Assert.Null(Bencode.Files(Bytes(text)));
    }

    [Fact]
    public void NestingWithoutEndIsRefusedNotFollowedToAStackOverflow()
    {
        Assert.Null(Bencode.Files(Bytes(new string('l', 100_000))));
    }
}
