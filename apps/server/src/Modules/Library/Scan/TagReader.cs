using System.Globalization;
using ATL;
using Fonoteca.Library.Browsing;

namespace Fonoteca.Library.Scan;

/// <summary>
/// A file's tags, as ATL reads them. Dates come from ffprobe's strings instead: ATL makes a whole
/// date of a year, which would claim a day nobody stated.
/// </summary>
internal static class TagReader
{
    /// <summary>ATL joins several values with this, which no tag holds.</summary>
    private const char Separator = '\u001f';

    private const string MusicBrainzOwner = "http://musicbrainz.org";

    private static readonly string[] CreditRoles =
        ["lyricist", "conductor", "arranger", "producer", "engineer", "mixer", "remixer"];

    static TagReader() => Settings.DisplayValueSeparator = Separator;

    /// <summary>What the audio says of itself.</summary>
    public static FileFacts Untagged(AudioStream audio, string audioHash) => new()
    {
        AudioHash = audioHash,
        Codec = audio.Codec,
        Profile = audio.Profile,
        Duration = audio.Duration,
        BitRateKbps = audio.BitRateKbps,
        BitDepth = audio.BitDepth,
        SamplingRate = audio.SamplingRate,
        ChannelCount = audio.ChannelCount,
    };

    public static FileFacts Read(string path, AudioStream audio, string audioHash)
    {
        // ATL answers the file's name for a title it lacks.
        var track = new Track(path);
        var tags = new Tags(track);
        var artists = Named(tags.All("artists"), Split(track.Artist), Mbids(tags.All("musicbrainzartistid")));
        var albumArtists = Named(
            tags.All("albumartists"),
            Split(track.AlbumArtist),
            Mbids(tags.All("musicbrainzalbumartistid")));
        var composers = Split(track.Composer);

        return Untagged(audio, audioHash) with
        {
            HasPicture = track.EmbeddedPictures.Count > 0,
            Title = Stated(audio.Tags, "title") is null ? null : Clean(track.Title),
            Album = Clean(track.Album),
            Artist = Printed(Split(track.Artist)),
            Artists = artists,
            AlbumArtist = Printed(Split(track.AlbumArtist)),
            AlbumArtists = albumArtists,
            Composers = composers,
            Credits = ReadCredits(track, tags, composers),
            TitleSort = Clean(track.SortTitle) ?? tags.First("titlesort"),
            AlbumSort = Clean(track.SortAlbum) ?? tags.First("albumsort"),
            ArtistSort = Clean(track.SortArtist) ?? tags.First("artistsort"),
            AlbumArtistSort = Clean(track.SortAlbumArtist) ?? tags.First("albumartistsort"),
            Track = Counted(track.TrackNumber, Stated(audio.Tags, "track", "tracknumber")),
            Disc = Counted(track.DiscNumber, Stated(audio.Tags, "disc", "discnumber")),
            DiscName = tags.First("discsubtitle") ?? tags.First("setsubtitle"),
            Date = Date(Stated(audio.Tags, "date", "year", "TDRC", "TYER")),
            ReleaseDate = Date(Stated(audio.Tags, "releasedate", "TDRL")),
            OriginalReleaseDate = Date(Stated(audio.Tags, "originaldate", "TDOR", "originalyear", "TORY")),
            Bpm = Counted((int?)track.BPM, Stated(audio.Tags, "bpm", "tbpm")),
            Comment = Clean(track.Comment),
            Genres = Split(track.Genre),
            Moods = tags.All("mood"),
            Groupings = tags.All("grouping") is { Count: > 0 } groupings ? groupings : Split(track.Group),
            Isrcs = Split(track.ISRC),
            Works = ReadWorks(tags),
            Movements = ReadMovements(tags),
            Loudness = ReadLoudness(tags),
            Explicit = tags.First("itunesadvisory") switch
            {
                "1" or "4" => ExplicitStatus.Explicit,
                "2" => ExplicitStatus.Clean,
                _ => null,
            },
            IsCompilation = (tags.First("compilation") ?? tags.First("cpil")) is { } flag ? flag == "1" : null,
            ReleaseTypes = tags.All("releasetype") is { Count: > 0 } types ? types : tags.All("musicbrainzalbumtype"),
            RecordLabels = tags.All("label") is { Count: > 0 } labels ? labels : Split(track.Publisher),
            Version = tags.First("albumversion") ?? tags.First("version"),
            RecordingId = Mbid(tags.First("musicbrainztrackid") ?? tags.RecordingFromUfid()),
            ReleaseId = Mbid(tags.First("musicbrainzalbumid")),
        };
    }

    public static PartialDate? Date(string? text)
    {
        var parts = (text ?? "").Split('T', ' ')[0].Split('-', '/');
        if (parts[0].Length != 4 || Number(parts[0]) is not { } year || year == 0)
        {
            return null;
        }

        var month = parts.Length > 1 && Number(parts[1]) is >= 1 and <= 12 and var stated ? stated : (int?)null;
        var day = month is not null && parts.Length > 2 && Number(parts[2]) is >= 1 and var given
            && given <= DateTime.DaysInMonth(year, month.Value)
                ? given
                : (int?)null;
        return new PartialDate(year, month, day);
    }

    /// <summary>A MusicBrainz id in one spelling, null where the tag holds none.</summary>
    public static string? Mbid(string? text) =>
        Guid.TryParse(text?.Replace("urn:mbid:", "", StringComparison.OrdinalIgnoreCase).Trim(), out var id)
            ? id.ToString()
            : null;

    /// <summary>Each keeps its place, as ids pair with names by it.</summary>
    private static List<string?> Mbids(List<string> values) => values.Select(Mbid).ToList();

    private static int? Number(string text) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : null;

    private static int? Positive(int? number) => number > 0 ? number : null;

    /// <summary>
    /// A number a tag states. ATL drops the sign of "-3" and reads it as 3, so a sign in the tag as
    /// ffprobe prints it is no number: a minus is a broken tag, not a position to guess at.
    /// </summary>
    private static int? Counted(int? number, string? stated) =>
        stated?.StartsWith('-') == true ? null : Positive(number);

    /// <summary>PostgreSQL stores no NUL, which a broken tag can hold.</summary>
    private static string? Clean(string? text) =>
        text?.Replace("\0", "", StringComparison.Ordinal).Trim() is { Length: > 0 } cleaned ? cleaned : null;

    private static List<string> Split(string? values) =>
        (values ?? "").Split(Separator).Select(Clean).OfType<string>().Distinct().ToList();

    private static string? Printed(List<string> values) => values.Count == 0 ? null : string.Join(", ", values);

    private static string? Stated(IReadOnlyDictionary<string, string> tags, params string[] keys) =>
        keys.Select(key => Clean(tags.GetValueOrDefault(key))).FirstOrDefault(value => value is not null);

    /// <summary>
    /// The separate names where the file states them, else the billing's. Ids belong to names only
    /// where there is one for each.
    /// </summary>
    private static List<NamedArtist> Named(
        List<string> separate,
        List<string> billed,
        List<string?> ids)
    {
        var names = separate.Count > 0 ? separate : billed;
        return names.Select((name, at) => new NamedArtist(name, ids.Count == names.Count ? ids[at] : null)).ToList();
    }

    private static List<NamedCredit> ReadCredits(Track track, Tags tags, List<string> composers)
    {
        var credits = composers.Select(name => new NamedCredit("composer", name)).ToList();

        // ATL reads these two into properties of their own, so they are never among its additional fields.
        credits.AddRange(Split(track.Lyricist).Select(name => new NamedCredit("lyricist", name)));
        credits.AddRange(Split(track.Conductor).Select(name => new NamedCredit("conductor", name)));
        foreach (var role in CreditRoles)
        {
            credits.AddRange(tags.All(role).Select(name => new NamedCredit(role, name)));
        }

        foreach (var performer in tags.All("performer"))
        {
            // "Name (instrument)", as Picard writes it.
            var open = performer.LastIndexOf(" (", StringComparison.Ordinal);
            credits.Add(open > 0 && performer.EndsWith(')')
                ? new NamedCredit("performer", performer[..open], performer[(open + 2)..^1])
                : new NamedCredit("performer", performer));
        }

        return credits;
    }

    private static List<SongWork> ReadWorks(Tags tags)
    {
        var ids = Mbids(tags.All("musicbrainzworkid"));
        var works = tags.All("work");
        return works.Select((name, at) => new SongWork(name, ids.Count == works.Count ? ids[at] : null)).ToList();
    }

    private static List<SongMovement> ReadMovements(Tags tags) =>
        (tags.First("movementname") ?? tags.First("mvnm")) is { } name
            ? [new SongMovement(
                name,
                Number(tags.First("movement") ?? tags.First("mvin") ?? ""),
                Number(tags.First("movementtotal") ?? ""))]
            : [];

    private static Loudness? ReadLoudness(Tags tags)
    {
        double? Figure(string key) =>
            double.TryParse(
                tags.First(key)?.Replace("dB", "", StringComparison.OrdinalIgnoreCase),
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out var figure) && double.IsFinite(figure)
                    ? figure
                    : null;

        var loudness = new Loudness(
            Figure("replaygaintrackgain"),
            Figure("replaygainalbumgain"),
            Figure("replaygaintrackpeak"),
            Figure("replaygainalbumpeak"));
        return loudness == new Loudness(null, null, null, null) ? null : loudness;
    }

    /// <summary>
    /// The tags ATL has no property for, found by one spelling across containers:
    /// "MUSICBRAINZ_ARTISTID", "MusicBrainz Artist Id" and an MP4 freeform atom are one key.
    /// </summary>
    private sealed class Tags
    {
        private readonly Dictionary<string, List<string>> _values = [];
        private readonly string? _ufid;

        public Tags(Track track)
        {
            foreach (var (key, value) in track.AdditionalFields)
            {
                if (key.Equals("UFID", StringComparison.OrdinalIgnoreCase))
                {
                    _ufid = value;
                    continue;
                }

                var name = key[(key.LastIndexOf(':') + 1)..]
                    .Replace("_", "", StringComparison.Ordinal)
                    .Replace(" ", "", StringComparison.Ordinal)
                    .ToLowerInvariant();
                _values[name] = Split(value);
            }
        }

        public List<string> All(string key) => _values.GetValueOrDefault(key) ?? [];

        public string? First(string key) => All(key) is [var first, ..] ? first : null;

        public string? RecordingFromUfid() =>
            _ufid?.StartsWith(MusicBrainzOwner, StringComparison.Ordinal) == true
                ? Clean(_ufid[MusicBrainzOwner.Length..])
                : null;
    }
}
