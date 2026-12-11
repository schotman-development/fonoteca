using System.Text.Json.Serialization;
using Fonoteca.Library.Browsing;
using Fonoteca.Library.Catalogue;

namespace Fonoteca.Library.Works;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ComposerShow
{
    All,
    Following,
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ComposerSort
{
    Name,
    MostAlbums,
}

/// <param name="FollowedNames">The names the caller follows, as typed: the join is by folded name, as follows are kept.</param>
public sealed record ComposerListQuery(MusicScope Scope, IReadOnlyCollection<string> FollowedNames)
{
    public string Text { get; init; } = "";
    public ComposerShow Show { get; init; } = ComposerShow.All;
    public ComposerSort Sort { get; init; } = ComposerSort.Name;
    public int Offset { get; init; }
    public int Count { get; init; } = Paging.DefaultCount;
}

/// <summary>
/// A composer the songs' tags name: the artist the index holds under that name, so the id is the artist's and a
/// portrait is served under it. <see cref="Born"/> and <see cref="Died"/> wait for MusicBrainz and are null until then.
/// </summary>
public sealed record ComposerListEntry(string Id, string Name, int WorkCount, int AlbumCount, bool HasCover)
{
    public int? Born { get; init; }
    public int? Died { get; init; }
}

public sealed record ComposerRecord(ComposerListEntry Entry, IReadOnlyList<WorkListEntry> Works, IReadOnlyList<AlbumListEntry> Albums);
