namespace Fonoteca.Library.Catalogue;

/// <summary>Every song once, as the Songs list pages through them within a scope.</summary>
public interface ILibrarySongs
{
    Task<Page<SongListEntry>> GetListAsync(SongListQuery query, CancellationToken cancellationToken);
}
