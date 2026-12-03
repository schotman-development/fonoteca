namespace Fonoteca.Library.Browsing;

public sealed record AlbumSummary
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required int SongCount { get; init; }
    public required TimeSpan Duration { get; init; }
    public required DateTimeOffset Added { get; init; }
    public string? Version { get; init; }
    public string? SortName { get; init; }

    /// <summary>The billing as printed; <see cref="Artists"/> is who it names.</summary>
    public string? Artist { get; init; }

    public string? ArtistId { get; init; }
    public IReadOnlyList<ArtistReference> Artists { get; init; } = [];
    public int? Year { get; init; }
    public PartialDate? ReleaseDate { get; init; }
    public PartialDate? OriginalReleaseDate { get; init; }
    public IReadOnlyList<string> Genres { get; init; } = [];
    public IReadOnlyList<string> Moods { get; init; } = [];
    public IReadOnlyList<string> ReleaseTypes { get; init; } = [];
    public IReadOnlyList<string> RecordLabels { get; init; } = [];
    public IReadOnlyList<DiscName> DiscNames { get; init; } = [];
    public bool? IsCompilation { get; init; }
    public ExplicitStatus? Explicit { get; init; }
    public string? MusicBrainzId { get; init; }
    public bool HasCover { get; init; }

    /// <summary>
    /// The album's own folder: the deepest one holding all its files, where it holds no other
    /// music. Null where there is none, as where that deepest folder is a root.
    /// </summary>
    public AlbumFolder? Folder { get; init; }
}

public sealed record AlbumFolder(string Id, string? ParentId);

public sealed record AlbumDetails(AlbumSummary Album, IReadOnlyList<Song> Songs);

public sealed record DiscName(int Disc, string Name);

public sealed record PartialDate(int Year, int? Month = null, int? Day = null);

public enum ExplicitStatus
{
    Explicit,
    Clean,
}
