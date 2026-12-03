using Fonoteca.Library.Browsing;
using Fonoteca.OpenSubsonic.Media;

namespace Fonoteca.OpenSubsonic.Browsing;

/// <summary>Library artists, albums and genres as payloads.</summary>
internal static class CatalogueMapping
{
    public static ArtistID3 ToArtist(ArtistSummary artist) => new ArtistID3
    {
        Id = artist.Id,
        Name = artist.Name,
        AlbumCount = artist.AlbumCount,
        SortName = artist.SortName,
        Disambiguation = artist.Disambiguation,
        MusicBrainzId = artist.MusicBrainzId,
        Roles = artist.Roles,
        CoverArt = artist.HasCover ? artist.Id : null,
    }.WithEverySupportedField();

    public static ArtistID3 ToArtist(ArtistReference artist) => new() { Id = artist.Id, Name = artist.Name };

    public static ArtistWithAlbumsID3 ToArtistWithAlbums(ArtistDetails details) =>
        new(ToArtist(details.Artist)) { Album = details.Albums.Select(ToAlbum).ToList() };

    public static AlbumID3 ToAlbum(AlbumSummary album) => new AlbumID3
    {
        Id = album.Id,
        Name = album.Name,
        SongCount = album.SongCount,
        Duration = SongMapping.Seconds(album.Duration),
        Created = album.Added,
        Version = album.Version,
        SortName = album.SortName,
        Artist = album.Artist,
        DisplayArtist = album.Artist,
        ArtistId = album.ArtistId,
        Artists = album.Artists.Select(ToArtist).ToList(),
        Year = album.Year,
        ReleaseDate = ToItemDate(album.ReleaseDate),
        OriginalReleaseDate = ToItemDate(album.OriginalReleaseDate),
        Genre = album.Genres.Count > 0 ? album.Genres[0] : null,
        Genres = album.Genres.Select(genre => new ItemGenre { Name = genre }).ToList(),
        Moods = album.Moods,
        ReleaseTypes = album.ReleaseTypes,
        RecordLabels = album.RecordLabels.Select(label => new RecordLabel { Name = label }).ToList(),
        DiscTitles = album.DiscNames.Select(disc => new DiscTitle { Disc = disc.Disc, Title = disc.Name }).ToList(),
        IsCompilation = album.IsCompilation,
        ExplicitStatus = SongMapping.ToExplicitStatus(album.Explicit),
        MusicBrainzId = album.MusicBrainzId,
        CoverArt = album.HasCover ? album.Id : null,
    }.WithEverySupportedField();

    public static AlbumID3WithSongs ToAlbumWithSongs(AlbumDetails details) =>
        new(ToAlbum(details.Album)) { Song = details.Songs.Select(SongMapping.ToChild).ToList() };

    public static Genre ToGenre(GenreCount genre) => new()
    {
        Value = genre.Name,
        SongCount = genre.SongCount,
        AlbumCount = genre.AlbumCount,
    };

    private static ItemDate? ToItemDate(PartialDate? date) =>
        date is null ? null : new ItemDate { Year = date.Year, Month = date.Month, Day = date.Day };
}
