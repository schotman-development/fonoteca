using Fonoteca.Library.Browsing;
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
    public string? RecordingId { get; private set; }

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
