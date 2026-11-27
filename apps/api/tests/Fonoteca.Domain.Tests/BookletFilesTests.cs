using Fonoteca.Domain.Catalogue;

namespace Fonoteca.Domain.Tests;

public sealed class BookletFilesTests
{
    [Theory]
    [InlineData("A/B/booklet.pdf", BookletKind.Booklet, "application/pdf")]
    [InlineData("A/B/Libretto (Act 1).PDF", BookletKind.Libretto, "application/pdf")]
    [InlineData("A/B/back.JPG", BookletKind.Artwork, "image/jpeg")]
    [InlineData("A/B/booklet-03.png", BookletKind.Artwork, "image/png")]
    [InlineData("A/B/disc.webp", BookletKind.Artwork, "image/webp")]
    public void ADocumentOrARasterPictureIsABooklet(string path, BookletKind kind, string mediaType)
    {
        var booklet = BookletFiles.Of(path);

        Assert.NotNull(booklet);
        Assert.Equal(kind, booklet.Kind);
        Assert.Equal(mediaType, booklet.MediaType);
    }

    [Theory]
    [InlineData("A/B/cover.jpg")]
    [InlineData("A/B/Folder.png")]
    [InlineData("A/B/front.jpeg")]
    [InlineData("A/B/artist.jpg")]
    [InlineData("A/B/01 Song.flac")]
    [InlineData("A/B/notes.txt")]
    [InlineData("A/B/diagram.svg")]
    [InlineData("A/B/.pdf")]
    [InlineData("A/B/booklet")]
    public void TheSleeveTheArtistsPicturesAndEverythingElseAreNot(string path) =>
        Assert.Null(BookletFiles.Of(path));

    [Fact]
    public void PagesComeInNaturalOrderAndOnlyBookletsAreKept()
    {
        var paths = new[] { "A/B/booklet-10.jpg", "A/B/cover.jpg", "A/B/booklet-2.jpg", "A/B/01.flac", "A/B/booklet.pdf" };

        Assert.Equal(
            ["A/B/booklet-2.jpg", "A/B/booklet-10.jpg", "A/B/booklet.pdf"],
            BookletFiles.In(paths).Select(booklet => booklet.Path));
    }
}
