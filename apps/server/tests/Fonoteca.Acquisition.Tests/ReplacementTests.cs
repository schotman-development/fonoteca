using Fonoteca.Acquisition.Download;

namespace Fonoteca.Acquisition.Tests;

public sealed class ReplacementTests : IDisposable
{
    private readonly string scratch = Directory.CreateTempSubdirectory("replacement").FullName;

    public void Dispose() => Directory.Delete(scratch, recursive: true);

    [Fact]
    public void AReRunDoesNotArchiveTheNewFileThatTookAnOldName()
    {
        var root = Path.Combine(scratch, "music");
        var folder = Path.Combine(root, "A", "B");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "01 Title.flac"), "old");
        var roots = new[] { new RootFolder(1, root) };
        var replaced = new ReplacedAlbum("x", "flac", 1, "A/B", [new ReplacedFile(1, "A/B/01 Title.flac")]);
        var archive = Path.Combine(scratch, "archive");

        Replacement.ArchiveOnce(replaced, roots, archive);
        File.WriteAllText(Path.Combine(folder, "01 Title.flac"), "new");
        Replacement.ArchiveOnce(replaced, roots, archive);

        Assert.Equal("new", File.ReadAllText(Path.Combine(folder, "01 Title.flac")));
        Assert.Equal("old", File.ReadAllText(Path.Combine(archive, "1", "A/B/01 Title.flac")));
    }
}
