using Fonoteca.Library.Browsing;
using Fonoteca.OpenSubsonic.Browsing;
using Fonoteca.OpenSubsonic.Media;

namespace Fonoteca.OpenSubsonic.Lists;

/// <summary>
/// An album as the folder views list it: the entry is the album's folder, so that
/// <c>getMusicDirectory</c> opens it, described by the album.
/// </summary>
internal static class AlbumEntryMapping
{
    /// <summary>The entries of the albums that have a folder.</summary>
    public static IEnumerable<Child> ToFolderEntries(IEnumerable<AlbumSummary> albums) =>
        albums.Where(album => album.Folder is not null).Select(album => ToChild(album, album.Folder!));

    public static Child ToChild(AlbumSummary album, AlbumFolder folder)
    {
        var described = CatalogueMapping.ToAlbum(album);
        return new Child
        {
            Id = folder.Id,
            Parent = folder.ParentId,
            IsDir = true,
            MediaType = "album",
            Title = described.Name,
            Name = described.Name,
            Album = described.Name,
            Artist = described.Artist,
            DisplayArtist = described.DisplayArtist,
            ArtistId = described.ArtistId,
            Artists = described.Artists,
            DisplayAlbumArtist = described.DisplayArtist,
            AlbumArtists = described.Artists,
            SongCount = described.SongCount,
            Duration = described.Duration,
            Created = described.Created,
            Year = described.Year,
            Genre = described.Genre,
            Genres = described.Genres,
            Moods = described.Moods,
            SortName = described.SortName,
            MusicBrainzId = described.MusicBrainzId,
            ExplicitStatus = described.ExplicitStatus,
            CoverArt = described.CoverArt,
        }.WithEverySupportedField();
    }
}
