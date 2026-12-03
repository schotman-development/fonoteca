using Fonoteca.Library.Browsing;
using Fonoteca.Library.Lists;

namespace Fonoteca.Library.Search;

/// <summary>
/// The artists, folders and songs a text matches; albums are searched through
/// <see cref="AlbumSelection.Matching"/>. An empty text matches everything, and the order is
/// stable, so a client can page through the whole library.
/// </summary>
public interface ILibrarySearch
{
    Task<IReadOnlyList<ArtistSummary>> SearchArtistsAsync(SearchQuery query, CancellationToken cancellationToken);

    Task<IReadOnlyList<Song>> SearchSongsAsync(SearchQuery query, CancellationToken cancellationToken);

    /// <summary>Leaves out the albums' own folders, before the page is cut.</summary>
    Task<IReadOnlyList<Folder>> SearchArtistFoldersAsync(SearchQuery query, CancellationToken cancellationToken);
}

public sealed record SearchQuery(string Text, int Offset, int Count)
{
    /// <summary>One <see cref="ILibraryFolders.GetRootsAsync"/> names.</summary>
    public int? RootId { get; init; }
}
