namespace Fonoteca.Library.Browsing;

public sealed record Song
{
    public required string Id { get; init; }
    public required string Title { get; init; }
    public required DateTimeOffset Added { get; init; }

    /// <summary>The folder the file is in, null where it lies directly under a root.</summary>
    public string? FolderId { get; init; }

    /// <summary>The file's path under its root.</summary>
    public required string Path { get; init; }

    public required long Size { get; init; }
    public required string Suffix { get; init; }
    public required string ContentType { get; init; }
    public TimeSpan? Duration { get; init; }
    public int? BitRateKbps { get; init; }
    public int? BitDepth { get; init; }
    public int? SamplingRate { get; init; }
    public int? ChannelCount { get; init; }

    public string? SortName { get; init; }
    public string? AlbumId { get; init; }
    public string? Album { get; init; }

    /// <summary>The billing as printed; <see cref="Artists"/> is who it names.</summary>
    public string? Artist { get; init; }

    public string? ArtistId { get; init; }
    public IReadOnlyList<ArtistReference> Artists { get; init; } = [];
    public string? AlbumArtist { get; init; }
    public IReadOnlyList<ArtistReference> AlbumArtists { get; init; } = [];
    public string? Composer { get; init; }
    public IReadOnlyList<Credit> Credits { get; init; } = [];

    public int? Track { get; init; }
    public int? Disc { get; init; }
    public int? Year { get; init; }
    public int? Bpm { get; init; }
    public string? Comment { get; init; }
    public IReadOnlyList<string> Genres { get; init; } = [];
    public IReadOnlyList<string> Moods { get; init; } = [];
    public IReadOnlyList<string> Groupings { get; init; } = [];
    public IReadOnlyList<string> Isrcs { get; init; } = [];
    public IReadOnlyList<SongWork> Works { get; init; } = [];
    public IReadOnlyList<SongMovement> Movements { get; init; } = [];
    public Loudness? Loudness { get; init; }
    public ExplicitStatus? Explicit { get; init; }
    public string? MusicBrainzId { get; init; }
    public bool HasCover { get; init; }
}

/// <summary>Somebody's part in a song, such as a producer, or a performer and their instrument.</summary>
public sealed record Credit(string Role, ArtistReference Artist, string? SubRole = null);

public sealed record SongWork(string Name, string? MusicBrainzId = null);

public sealed record SongMovement(string Name, int? Number = null, int? Count = null);

/// <summary>ReplayGain figures: gains in dB, peaks as sample values.</summary>
public sealed record Loudness(double? TrackGain, double? AlbumGain, double? TrackPeak, double? AlbumPeak);

public sealed record GenreCount(string Name, int SongCount, int AlbumCount);
