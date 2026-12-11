using Fonoteca.Kernel.NeedsYou;
using Fonoteca.Library.Duplicates;
using Fonoteca.Library.Identify;
using Fonoteca.Library.Incomplete;
using Fonoteca.Library.Quality.Integrity;

namespace Fonoteca.Library.Needs;

/// <summary>What the library reports to Needs you: the four kinds it settles itself.</summary>
internal sealed class LibraryNeeds(
    IUnidentifiedFolders unidentifiedFolders,
    IDuplicates duplicates,
    IIncompleteAlbums incompleteAlbums,
    IDamagedFiles damagedFiles)
    : INeedsYouSource
{
    public async Task<IReadOnlyList<NeedCount>> CountAsync(CancellationToken cancellationToken) =>
    [
        new(NeedKind.Unidentified, await unidentifiedFolders.CountAsync(cancellationToken).ConfigureAwait(false)),
        new(NeedKind.Duplicates, (await duplicates.ListAsync(cancellationToken).ConfigureAwait(false)).Count),
        new(NeedKind.Incomplete, (await incompleteAlbums.ListAsync(cancellationToken).ConfigureAwait(false)).Count),
        new(NeedKind.Damaged, (await damagedFiles.ListAsync(cancellationToken).ConfigureAwait(false)).Count),
    ];
}
