using Fonoteca.Library.Browsing;
using Fonoteca.OpenSubsonic.Annotation;
using Fonoteca.OpenSubsonic.Media;

namespace Fonoteca.OpenSubsonic.Browsing;

/// <summary>Library folders as the folder views show them.</summary>
internal static class FolderMapping
{
    public static Artist ToArtist(Folder folder, AccountMarks marks)
    {
        var own = marks.Of(folder.Id);
        return new Artist
        {
            Id = folder.Id,
            Name = folder.Name,
            CoverArt = CoverArt(folder),
            Starred = own.Starred,
            UserRating = own.UserRating,
        };
    }

    public static MusicDirectory ToDirectory(FolderListing listing, AccountMarks marks)
    {
        var own = marks.Of(listing.Folder.Id);
        return new MusicDirectory
        {
            Id = listing.Folder.Id,
            Parent = listing.Folder.ParentId,
            Name = listing.Folder.Name,
            Starred = own.Starred,
            UserRating = own.UserRating,
            PlayCount = own.PlayCount,
            Child = listing.Contents.Folders.Select(folder => ToChild(folder, marks))
                .Concat(listing.Contents.Songs.Select(song => SongMapping.ToChild(song, marks)))
                .ToList(),
        };
    }

    private static Child ToChild(Folder folder, AccountMarks marks)
    {
        var own = marks.Of(folder.Id);
        return new Child
        {
            Id = folder.Id,
            Parent = folder.ParentId,
            IsDir = true,
            Title = folder.Name,
            Name = folder.Name,
            Created = folder.Added,
            CoverArt = CoverArt(folder),
            Starred = own.Starred,
            UserRating = own.UserRating,
            PlayCount = own.PlayCount,
            Played = own.Played,
        }.WithEverySupportedField();
    }

    private static string? CoverArt(Folder folder) => folder.HasCover ? folder.Id : null;
}
