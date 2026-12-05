using Fonoteca.Library.Browsing;
using Fonoteca.Library.Retrieval;
using Fonoteca.Library.Scan;

namespace Fonoteca.Library.Tests;

public sealed class RuleTests
{
    [Theory]
    [InlineData("Artist/Album", "Artist/Album")]
    [InlineData("Artist/Album/CD1", "Artist/Album")]
    [InlineData("Artist/Album/disc 02 - live", "Artist/Album")]
    [InlineData("Artist/Discovery", "Artist/Discovery")]
    [InlineData("CD1", "")]
    [InlineData("", "")]
    public void ADiscFolderCountsAsItsParent(string directory, string album) =>
        Assert.Equal(album, LibraryPath.AlbumDirectoryOf(directory));

    [Theory]
    [InlineData("11111111-2222-3333-4444-5555555555AB")]
    [InlineData(" {11111111-2222-3333-4444-5555555555ab} ")]
    [InlineData("urn:mbid:11111111-2222-3333-4444-5555555555ab")]
    public void AMusicBrainzIdHasOneSpelling(string text) =>
        Assert.Equal("11111111-2222-3333-4444-5555555555ab", TagReader.Mbid(text));

    [Fact]
    public void ANameWithoutAnIdJoinsTheOnlyArtistWithAnIdUnderIt()
    {
        var names = new ArtistNames([new("Björk", "A"), new("Nina", "B"), new("nina", "C")]);

        Assert.Equal(names.IdOf(new("Björk", "a")), names.IdOf(new("BJORK")));
        Assert.NotEqual(names.IdOf(new("Nina", "B")), names.IdOf(new("Nina")));
        Assert.Equal(names.IdOf(new("NINA")), names.IdOf(new("nina")));
    }

    [Theory]
    [InlineData("1969", 1969, null, null)]
    [InlineData("1969-09", 1969, 9, null)]
    [InlineData("1969-09-26T10:00", 1969, 9, 26)]
    [InlineData("1969-02-30", 1969, 2, null)]
    [InlineData("1969-13-01", 1969, null, null)]
    public void ADateStaysAsPartialAsStated(string text, int year, int? month, int? day) =>
        Assert.Equal(new PartialDate(year, month, day), TagReader.Date(text));

    [Theory]
    [InlineData("")]
    [InlineData("0000")]
    [InlineData("69")]
    [InlineData("next year")]
    [InlineData(null)]
    public void WhatIsNoDateIsNone(string? text) => Assert.Null(TagReader.Date(text));

    [Fact]
    public void ReadsTimesAndTheOffsetFromAnLrcFile()
    {
        var track = LyricsReader.Parse("[ar: A]\r\n[offset: 250]\r\n[00:02.50][00:01]again\r\nstray")!;

        Assert.Equal(TimeSpan.FromMilliseconds(250), track.Offset);
        Assert.Equal(
            [(1.0, "again"), (2.5, "again")],
            track.Lines.Select(line => (line.Start!.Value.TotalSeconds, line.Text)));
    }

    [Fact]
    public void WordsWithoutTimesAreUntimedAndNothingIsNone()
    {
        Assert.Null(Assert.Single(LyricsReader.Parse("words")!.Lines).Start);
        Assert.Null(LyricsReader.Parse("[ar: A]\n\n"));
    }
}
