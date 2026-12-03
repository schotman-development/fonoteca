using Fonoteca.Library.Browsing;
using Fonoteca.OpenSubsonic.Media;

namespace Fonoteca.OpenSubsonic.Browsing;

/// <summary>Library folders as the folder views show them.</summary>
internal static class FolderMapping
{
    public static Artist ToArtist(Folder folder) => new()
    {
        Id = folder.Id,
        Name = folder.Name,
        CoverArt = CoverArt(folder),
    };

    public static MusicDirectory ToDirectory(FolderListing listing) => new()
    {
        Id = listing.Folder.Id,
        Parent = listing.Folder.ParentId,
        Name = listing.Folder.Name,
        Child = listing.Contents.Folders.Select(ToChild)
            .Concat(listing.Contents.Songs.Select(SongMapping.ToChild))
            .ToList(),
    };

    private static Child ToChild(Folder folder) => new Child
    {
        Id = folder.Id,
        Parent = folder.ParentId,
        IsDir = true,
        Title = folder.Name,
        Name = folder.Name,
        Created = folder.Added,
        CoverArt = CoverArt(folder),
    }.WithEverySupportedField();

    private static string? CoverArt(Folder folder) => folder.HasCover ? folder.Id : null;
}
