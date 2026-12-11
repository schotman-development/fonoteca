using Fonoteca.Library.Browsing;

namespace Fonoteca.Library.Catalogue;

/// <summary>The artists as the admin screens list and open them, within a <see cref="MusicScope"/>.</summary>
public interface ILibraryArtists
{
    Task<Page<ArtistListEntry>> GetListAsync(ArtistListQuery query, CancellationToken cancellationToken);

    /// <summary>Null where the caller may see no song naming the artist.</summary>
    Task<ArtistRecord?> FindAsync(
        string artistId,
        MusicScope scope,
        IReadOnlyCollection<string> followedNames,
        CancellationToken cancellationToken);
}
