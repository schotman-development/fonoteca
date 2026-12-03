using Fonoteca.OpenSubsonic.Browsing;

namespace Fonoteca.OpenSubsonic.Media;

/// <summary>
/// An OpenSubsonic field the server supports is sent even where nothing is known, empty, so a
/// client can tell what is supported. The account's marks and fields not served yet stay out where
/// nothing is known, as a date or a rating has no empty value.
/// </summary>
internal static class SupportedFields
{
    public static Child WithEverySupportedField(this Child child) => child with
    {
        MediaType = child.MediaType ?? string.Empty,
        BitDepth = child.BitDepth ?? 0,
        SamplingRate = child.SamplingRate ?? 0,
        ChannelCount = child.ChannelCount ?? 0,
        Bpm = child.Bpm ?? 0,
        Comment = child.Comment ?? string.Empty,
        SortName = child.SortName ?? string.Empty,
        MusicBrainzId = child.MusicBrainzId ?? string.Empty,
        Isrc = child.Isrc ?? [],
        Genres = child.Genres ?? [],
        Artists = child.Artists ?? [],
        DisplayArtist = child.DisplayArtist ?? string.Empty,
        AlbumArtists = child.AlbumArtists ?? [],
        DisplayAlbumArtist = child.DisplayAlbumArtist ?? string.Empty,
        Contributors = child.Contributors ?? [],
        DisplayComposer = child.DisplayComposer ?? string.Empty,
        Moods = child.Moods ?? [],
        ReplayGain = child.ReplayGain ?? new ReplayGain(),
        ExplicitStatus = child.ExplicitStatus ?? string.Empty,
        Works = child.Works ?? [],
        Movements = child.Movements ?? [],
        Groupings = child.Groupings ?? [],
    };

    public static AlbumID3 WithEverySupportedField(this AlbumID3 album) => album with
    {
        Version = album.Version ?? string.Empty,
        SortName = album.SortName ?? string.Empty,
        MusicBrainzId = album.MusicBrainzId ?? string.Empty,
        DisplayArtist = album.DisplayArtist ?? string.Empty,
        ReleaseDate = album.ReleaseDate ?? new ItemDate(),
        OriginalReleaseDate = album.OriginalReleaseDate ?? new ItemDate(),
        IsCompilation = album.IsCompilation ?? false,
        ExplicitStatus = album.ExplicitStatus ?? string.Empty,
    };

    public static ArtistID3 WithEverySupportedField(this ArtistID3 artist) => artist with
    {
        SortName = artist.SortName ?? string.Empty,
        MusicBrainzId = artist.MusicBrainzId ?? string.Empty,
        Disambiguation = artist.Disambiguation ?? string.Empty,
    };
}
