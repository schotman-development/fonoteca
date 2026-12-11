namespace Fonoteca.Library.Catalogue;

/// <summary>
/// One search over artists, albums, songs and works, typed. Works are what the songs' tags name; where one
/// is stated with a MusicBrainz id that is its identity, else its name folded. Results rank by how well the
/// title answers the text, then by kind, then in each kind's own order.
/// </summary>
public interface ILibraryFind
{
    Task<IReadOnlyList<SearchHit>> SearchAsync(FindQuery query, CancellationToken cancellationToken);
}
