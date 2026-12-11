using System.Text.Json.Serialization;
using Fonoteca.Library.Browsing;

namespace Fonoteca.Library.Catalogue;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ArtistShow
{
    /// <summary>Everybody a song in the scope names, composers and players included.</summary>
    All,

    /// <summary>Only those an album is billed to.</summary>
    AlbumArtists,

    Following,
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ArtistSort
{
    Name,
    MostAlbums,
}

/// <param name="FollowedNames">The names the caller follows, as they were typed: the join is by folded name, as follows are kept.</param>
public sealed record ArtistListQuery(MusicScope Scope, IReadOnlyCollection<string> FollowedNames)
{
    public string Text { get; init; } = "";
    public ArtistShow Show { get; init; } = ArtistShow.All;
    public ArtistSort Sort { get; init; } = ArtistSort.Name;
    public int Offset { get; init; }
    public int Count { get; init; } = Paging.DefaultCount;
}

/// <param name="Genres">The three most often on the artist's songs, as spelled most often.</param>
public sealed record ArtistListEntry(ArtistSummary Artist, IReadOnlyList<string> Genres, bool IsFollowed);

/// <summary>An artist opened: their albums held, as the album list shows them.</summary>
public sealed record ArtistRecord(ArtistListEntry Entry, IReadOnlyList<AlbumListEntry> Albums);
