using Fonoteca.Library.Browsing;
using Fonoteca.Library.Catalogue;

namespace Fonoteca.Library.Works;

/// <summary>The works the songs' tags name, listed and opened, within a <see cref="MusicScope"/>.</summary>
public interface ILibraryWorks
{
    Task<Page<WorkListEntry>> GetListAsync(WorkListQuery query, CancellationToken cancellationToken);

    /// <summary>Null where the caller may see no song naming the work.</summary>
    Task<WorkRecord?> FindAsync(string workId, MusicScope scope, CancellationToken cancellationToken);
}

/// <summary>The composers the songs' tags name, listed and opened, within a <see cref="MusicScope"/>.</summary>
public interface ILibraryComposers
{
    Task<Page<ComposerListEntry>> GetListAsync(ComposerListQuery query, CancellationToken cancellationToken);

    /// <summary>Null where the caller may see no song naming the composer.</summary>
    Task<ComposerRecord?> FindAsync(string composerId, MusicScope scope, CancellationToken cancellationToken);
}
