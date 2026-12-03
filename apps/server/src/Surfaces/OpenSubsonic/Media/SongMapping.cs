using Fonoteca.Library.Browsing;
using Fonoteca.OpenSubsonic.Annotation;
using Fonoteca.OpenSubsonic.Browsing;

namespace Fonoteca.OpenSubsonic.Media;

/// <summary>A library song as the <c>Child</c> every method names songs with.</summary>
internal static class SongMapping
{
    public static Child ToChild(Song song, AccountMarks marks)
    {
        var own = marks.Of(song.Id);
        return Describe(song) with
        {
            Starred = own.Starred,
            UserRating = own.UserRating,
            PlayCount = own.PlayCount,
            Played = own.Played,
        };
    }

    private static Child Describe(Song song) => new Child
    {
        Id = song.Id,
        Parent = song.FolderId,
        IsDir = false,
        IsVideo = false,
        Type = "music",
        MediaType = "song",
        Title = song.Title,
        Created = song.Added,
        Path = song.Path,
        Size = song.Size,
        Suffix = song.Suffix,
        ContentType = song.ContentType,
        Duration = song.Duration is { } duration ? Seconds(duration) : null,
        BitRate = song.BitRateKbps,
        BitDepth = song.BitDepth,
        SamplingRate = song.SamplingRate,
        ChannelCount = song.ChannelCount,
        SortName = song.SortName,
        AlbumId = song.AlbumId,
        Album = song.Album,
        Artist = song.Artist,
        DisplayArtist = song.Artist,
        ArtistId = song.ArtistId,
        Artists = song.Artists.Select(CatalogueMapping.ToArtist).ToList(),
        DisplayAlbumArtist = song.AlbumArtist,
        AlbumArtists = song.AlbumArtists.Select(CatalogueMapping.ToArtist).ToList(),
        DisplayComposer = song.Composer,
        Contributors = song.Credits.Select(ToContributor).ToList(),
        Track = song.Track,
        DiscNumber = song.Disc,
        Year = song.Year,
        Bpm = song.Bpm,
        Comment = song.Comment,
        Genre = song.Genres.Count > 0 ? song.Genres[0] : null,
        Genres = song.Genres.Select(genre => new ItemGenre { Name = genre }).ToList(),
        Moods = song.Moods,
        Groupings = song.Groupings,
        Isrc = song.Isrcs,
        Works = song.Works.Select(work => new Work { Name = work.Name, MusicBrainzId = work.MusicBrainzId }).ToList(),
        Movements = song.Movements
            .Select(movement => new Movement { Name = movement.Name, Number = movement.Number, Count = movement.Count })
            .ToList(),
        ReplayGain = ToReplayGain(song.Loudness),
        ExplicitStatus = ToExplicitStatus(song.Explicit),
        MusicBrainzId = song.MusicBrainzId,
        CoverArt = song.HasCover ? song.Id : null,
    }.WithEverySupportedField();

    public static int Seconds(TimeSpan duration) => (int)Math.Round(duration.TotalSeconds);

    public static string? ToExplicitStatus(ExplicitStatus? status) => status switch
    {
        ExplicitStatus.Explicit => "explicit",
        ExplicitStatus.Clean => "clean",
        _ => null,
    };

    private static Contributor ToContributor(Credit credit) => new()
    {
        Role = credit.Role,
        SubRole = credit.SubRole,
        Artist = CatalogueMapping.ToArtist(credit.Artist),
    };

    private static ReplayGain? ToReplayGain(Loudness? loudness) => loudness is null
        ? null
        : new ReplayGain
        {
            TrackGain = loudness.TrackGain,
            AlbumGain = loudness.AlbumGain,
            TrackPeak = loudness.TrackPeak,
            AlbumPeak = loudness.AlbumPeak,
        };
}
