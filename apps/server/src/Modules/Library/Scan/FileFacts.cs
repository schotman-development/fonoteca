using Fonoteca.Library.Browsing;

namespace Fonoteca.Library.Scan;

/// <summary>What one audio file says about itself: its tags and its audio.</summary>
internal sealed record FileFacts
{
    /// <summary>A hash of the audio packets, which retagging leaves as it was.</summary>
    public required string AudioHash { get; init; }

    public string? Codec { get; init; }
    public string? Profile { get; init; }
    public TimeSpan? Duration { get; init; }
    public int? BitRateKbps { get; init; }
    public int? BitDepth { get; init; }
    public int? SamplingRate { get; init; }
    public int? ChannelCount { get; init; }
    public bool HasPicture { get; init; }

    public string? Title { get; init; }
    public string? Album { get; init; }

    /// <summary>The billing as printed, and the names it is made of.</summary>
    public string? Artist { get; init; }

    public IReadOnlyList<NamedArtist> Artists { get; init; } = [];
    public string? AlbumArtist { get; init; }
    public IReadOnlyList<NamedArtist> AlbumArtists { get; init; } = [];
    public IReadOnlyList<string> Composers { get; init; } = [];
    public IReadOnlyList<NamedCredit> Credits { get; init; } = [];

    public string? TitleSort { get; init; }
    public string? AlbumSort { get; init; }
    public string? ArtistSort { get; init; }
    public string? AlbumArtistSort { get; init; }

    public int? Track { get; init; }
    public int? Disc { get; init; }
    public string? DiscName { get; init; }
    public PartialDate? Date { get; init; }
    public PartialDate? ReleaseDate { get; init; }
    public PartialDate? OriginalReleaseDate { get; init; }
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
    public bool? IsCompilation { get; init; }
    public IReadOnlyList<string> ReleaseTypes { get; init; } = [];
    public IReadOnlyList<string> RecordLabels { get; init; } = [];
    public string? Version { get; init; }
    public string? RecordingId { get; init; }
    public string? ReleaseId { get; init; }
}

internal sealed record NamedArtist(string Name, string? MusicBrainzId = null);

internal sealed record NamedCredit(string Role, string Name, string? SubRole = null);
