using System.Globalization;
using System.Text;
using Fonoteca.Acquisition.Download;
using Fonoteca.Library;
using Fonoteca.Library.Browsing;
using Fonoteca.Library.Scan;
using Fonoteca.Library.Search;
using Fonoteca.Sdk.Downloads;

namespace Fonoteca.Host;

/// <summary>The music folders, as Acquisition files albums into them.</summary>
internal sealed class MusicRootsFromLibrary(LibraryOptions options) : IMusicRoots
{
    public IReadOnlyList<RootFolder> Roots { get; } = [.. options.Roots.Select(root => new RootFolder(root.Id, root.Path))];
}

/// <summary>Has the library catch up once an album is filed.</summary>
internal sealed class ScanAfterFiling(ILibraryScan scan) : IMusicFiled
{
    public Task FiledAsync(CancellationToken cancellationToken) => scan.StartAsync(cancellationToken);
}

/// <summary>
/// Which albums the library holds of an artist and title: modules do not reference each other, so
/// this is where Acquisition's question meets what the index knows. An artist and a title are the
/// same when they are alike but for case and accents.
/// </summary>
internal sealed class HeldAlbumsInLibrary(ILibrarySearch search, ILibraryCatalogue catalogue) : IHeldAlbums
{
    // Artists whose name merely contains the asked one: enough to find the one that is it.
    private const int ArtistsLooked = 20;

    public async Task<IReadOnlyList<string>> FindAsync(string artist, string title, CancellationToken cancellationToken)
    {
        var held = new List<string>();
        var artists = await search.SearchArtistsAsync(new SearchQuery(artist, 0, ArtistsLooked, MusicScope.Everything), cancellationToken).ConfigureAwait(false);
        foreach (var match in artists.Where(candidate => Folded(candidate.Name) == Folded(artist)))
        {
            var details = await catalogue.FindArtistAsync(match.Id, MusicScope.Everything, cancellationToken).ConfigureAwait(false);
            held.AddRange(details?.Albums
                .Where(album => Folded(album.Name) == Folded(title))
                .Select(album => $"{match.Name}: {album.Name} ({album.SongCount} songs)") ?? []);
        }

        return held;
    }

    private static string Folded(string text)
    {
        var folded = new StringBuilder(text.Length);
        foreach (var character in text.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)
            {
                folded.Append(char.ToLowerInvariant(character));
            }
        }

        return folded.ToString().Normalize(NormalizationForm.FormC).Trim();
    }
}
