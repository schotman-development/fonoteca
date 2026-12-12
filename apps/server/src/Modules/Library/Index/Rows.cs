using System.Text.Json.Serialization;
using Fonoteca.Library.Browsing;
using Fonoteca.Library.Identify.Recognition;
using Fonoteca.Library.Scan;

namespace Fonoteca.Library.Index;

internal interface IRooted
{
    int RootId { get; }
}

/// <summary>One file. Files with the same audio have the same <see cref="SongId"/>.</summary>
internal sealed class SongRow : IRooted
{
    /// <summary>A hash of the root and the path, which can be longer than an index takes.</summary>
    public required string Key { get; init; }

    public required int RootId { get; init; }
    public required string Path { get; init; }
    public required string SongId { get; init; }
    public string? AlbumId { get; init; }
    public string? FolderId { get; init; }
    public required long Size { get; init; }
    public required DateTimeOffset Modified { get; init; }
    public required DateTimeOffset Added { get; init; }
    public int Disc { get; init; }
    public int Track { get; init; }
    public int? Year { get; init; }
    public required string[] Genres { get; init; }
    public required string[] GenreKeys { get; init; }
    public required string[] ArtistIds { get; init; }
    public required string TitleKey { get; init; }

    /// <summary>The recording's MusicBrainz id, which the database reads out of <see cref="Song"/>.</summary>
    [JsonIgnore]
    public string? RecordingId { get; private set; }

    /// <summary>What the file is, which the database reads out of <see cref="Facts"/> so a library is counted by it without reading every row.</summary>
    [JsonIgnore]
    public string? Codec { get; private set; }

    [JsonIgnore]
    public int? BitDepth { get; private set; }
    [JsonIgnore]
    public int? SamplingRate { get; private set; }
    [JsonIgnore]
    public int? BitRateKbps { get; private set; }

    public required string ArtistKey { get; init; }
    public required string SearchText { get; init; }
    public string? CoverPath { get; init; }
    public required Song Song { get; init; }
    public required FileFacts Facts { get; init; }
}

internal sealed class AlbumRow : IRooted
{
    public required string Id { get; init; }
    public required int RootId { get; init; }

    /// <summary>The album's own folder, as <see cref="AlbumSummary.Folder"/> names it.</summary>
    public string? FolderId { get; init; }

    public required string SortKey { get; init; }
    public required string ArtistSortKey { get; init; }
    public required string SearchText { get; init; }
    public int? Year { get; init; }
    public required DateTimeOffset Added { get; init; }
    public required string[] GenreKeys { get; init; }
    public required string[] ArtistIds { get; init; }
    public string? CoverPath { get; init; }

    /// <summary>The first song file with a picture of its own.</summary>
    public string? PicturePath { get; init; }

    /// <summary>The album's MusicBrainz release id and whether it names a label, which the database reads out of <see cref="Summary"/>.</summary>
    [JsonIgnore]
    public string? MusicBrainzId { get; private set; }

    [JsonIgnore]
    public bool HasLabel { get; private set; }

    public required AlbumSummary Summary { get; init; }
}

/// <summary>A directory holding music, somewhere below it or in it.</summary>
internal sealed class FolderRow : IRooted
{
    public required string Id { get; init; }
    public required int RootId { get; init; }
    public string? ParentId { get; init; }
    public required string Path { get; init; }
    public required string Name { get; init; }
    public required string SortKey { get; init; }
    public required DateTimeOffset Added { get; init; }
    public required bool IsAlbum { get; init; }
    public string? CoverPath { get; init; }
    public string? PicturePath { get; init; }

    public bool HasCover => CoverPath is not null || PicturePath is not null;

    public Folder ToFolder() =>
        new() { Id = Id, ParentId = ParentId, Name = Name, Added = Added, HasCover = HasCover };
}

internal sealed class ArtistRow
{
    public required string Id { get; init; }
    public required string SortKey { get; init; }
    public required string SearchText { get; init; }

    /// <summary>The artist's MusicBrainz id, which the database reads out of <see cref="Summary"/>.</summary>
    public string? MusicBrainzId { get; private set; }

    public int? ImageRootId { get; init; }
    public string? ImagePath { get; init; }

    /// <summary>What each music folder says of the artist, so a reader sees only what its own folders say.</summary>
    public required IReadOnlyList<ArtistPart> Parts { get; init; }

    /// <summary>Its album count is nothing here: that depends on what the reader may see.</summary>
    public required ArtistSummary Summary { get; init; }
}

/// <summary>What the files of one music folder say of an artist.</summary>
/// <param name="MusicBrainzId">Only an id a tag of this folder states.</param>
/// <param name="Files">How many files name the artist, which settles the spelling where folders differ.</param>
internal sealed record ArtistPart(
    int RootId,
    string Name,
    string? SortName,
    string? MusicBrainzId,
    IReadOnlyList<string> Roles,
    int Files);

/// <summary>One row, about the index as a whole.</summary>
internal sealed class StateRow
{
    public const int OnlyId = 1;

    public int Id { get; init; } = OnlyId;
    public required DateTimeOffset LastChanged { get; init; }
}

/// <summary>
/// A person's answer to one question of the Needs-you queues. Unlike every other row here a scan cannot
/// read it again from the files, so nothing the scan does touches it.
/// </summary>
internal sealed class DecisionRow
{
    public required string Kind { get; init; }

    /// <summary>What was asked about: a duplicate group, an album or a file.</summary>
    public required string Subject { get; init; }

    /// <summary>The copy kept, or the plain fact that the answer was given.</summary>
    public required string Answer { get; init; }

    /// <summary>What the library looked like when it was answered; the answer stands only while it still does.</summary>
    public required string Basis { get; init; }

    public required DateTimeOffset DecidedUtc { get; init; }
}

/// <summary>What the analysis filters measured of one file. Kept because measuring a whole library takes hours.</summary>
internal sealed class AnalysisRow
{
    /// <summary>The song row's key, the file's place.</summary>
    public required string SongKey { get; init; }

    /// <summary>The file as it was measured: a different size or time means the answer is stale.</summary>
    public required long Size { get; init; }

    public required DateTimeOffset Modified { get; init; }

    /// <summary>Null where the file gave no figure: silence, or audio ffmpeg could not decode. The row still says it was asked.</summary>
    public double? IntegratedLufs { get; init; }

    public double? PeakDb { get; init; }
    public int? BitDepth { get; init; }
    public required DateTimeOffset MeasuredUtc { get; init; }
}

/// <summary>What decoding one file to its end said. Kept because a decode of a whole library takes hours.</summary>
internal sealed class IntegrityRow
{
    /// <summary>The song row's key, the file's place.</summary>
    public required string SongKey { get; init; }

    /// <summary>The file as it was decoded: a different size or time means the answer is stale.</summary>
    public required long Size { get; init; }

    public required DateTimeOffset Modified { get; init; }
    public required bool IsDamaged { get; init; }

    /// <summary>What the decoder objected to; null for an intact file.</summary>
    public string? Message { get; init; }

    public required DateTimeOffset CheckedUtc { get; init; }
}

/// <summary>What AcoustID said of one file. Kept because asking about a whole library takes hours at its rate limit.</summary>
internal sealed class IdentificationRow
{
    /// <summary>The song row's key, the file's place.</summary>
    public required string SongKey { get; init; }

    /// <summary>The file as it was asked about: a different size or time means the answer is stale.</summary>
    public required long Size { get; init; }

    public required DateTimeOffset Modified { get; init; }
    public required IdentificationOutcome Outcome { get; init; }

    /// <summary>The MusicBrainz recording; null unless identified. The row says "we asked" either way.</summary>
    public string? RecordingId { get; init; }

    public double? Score { get; init; }
    public required DateTimeOffset CheckedUtc { get; init; }
}
