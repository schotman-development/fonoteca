using Fonoteca.Library.Browsing;

namespace Fonoteca.Library.Lists;

/// <summary>Which albums, in which order.</summary>
public abstract record AlbumSelection
{
    public sealed record AtRandom : AlbumSelection;

    public sealed record NewestFirst : AlbumSelection;

    public sealed record ByName : AlbumSelection;

    public sealed record ByArtist : AlbumSelection;

    /// <summary>
    /// The years from one to the other, both included, in that direction: latest first where
    /// <paramref name="From"/> is the later one.
    /// </summary>
    public sealed record InYears(int From, int To) : AlbumSelection;

    public sealed record InGenre(string Genre) : AlbumSelection;

    /// <summary>The albums a text matches, all of them where it is empty, in a stable order.</summary>
    public sealed record Matching(string Text) : AlbumSelection;

    /// <summary>The albums among these ids, in this order, each album once.</summary>
    public sealed record Among(IReadOnlyList<string> Ids) : AlbumSelection;
}

public sealed record AlbumQuery(AlbumSelection Selection)
{
    public int? RootId { get; init; }

    /// <summary>
    /// For the folder views: albums with no folder are left out before the page is cut, and in
    /// <see cref="AlbumSelection.Among"/> the id of an album's folder names the album too.
    /// </summary>
    public bool ForFolderViews { get; init; }

    public int Offset { get; init; }
    public int Count { get; init; } = int.MaxValue;
}

public sealed record RandomSongQuery(int Count)
{
    public string? Genre { get; init; }
    public int? FromYear { get; init; }
    public int? ToYear { get; init; }
    public int? RootId { get; init; }
}

public sealed record GenreSongQuery(string Genre, int Offset, int Count)
{
    public int? RootId { get; init; }
}

/// <summary>A folder, and whether it is an album's own (<see cref="AlbumSummary.Folder"/>).</summary>
public sealed record FoundFolder(Folder Folder, bool IsAlbum);
