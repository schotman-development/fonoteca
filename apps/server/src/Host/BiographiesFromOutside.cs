using Fonoteca.Insights;
using Fonoteca.Library.Browsing;
using Fonoteca.Library.Insights;

namespace Fonoteca.Host;

/// <summary>
/// Gives the library the text written about an artist: modules do not reference each other, so this is
/// where an artist the library holds meets the MusicBrainz id the services know it by.
/// </summary>
internal sealed class BiographiesFromOutside(ILibraryCatalogue catalogue, IOutsideFacts facts) : ILibraryBiographies
{
    public async Task<ArtistBiography?> FindAsync(string artistId, MusicScope scope, CancellationToken cancellationToken)
    {
        if (await catalogue.FindArtistAsync(artistId, scope, cancellationToken).ConfigureAwait(false) is not { } details)
        {
            return null;
        }

        var known = details.Artist.MusicBrainzId is { } id
            ? await facts.FindArtistAsync(id, cancellationToken).ConfigureAwait(false)
            : null;
        return new ArtistBiography(known?.Biography, known?.Url);
    }
}
