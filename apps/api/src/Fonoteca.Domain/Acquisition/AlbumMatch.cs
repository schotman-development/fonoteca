using Fonoteca.Domain.Catalogue;

namespace Fonoteca.Domain.Acquisition;

/// <summary>What an album is called, billed and keyed on, for comparing across catalogues.</summary>
public readonly record struct AlbumKey(string Title, string? Artist, string? ReleaseDate, string? Barcode);

/// <summary>Which of a provider's albums is a given catalogue record, if any.</summary>
/// <remarks>
/// <b>The barcode is tried across every result before any title is</b>, and not
/// per-album, because the first row whose title happens to fold to ours is
/// routinely a different pressing of it — and where a barcode agrees anywhere
/// in the list, that row is the pressing, not merely the album.
///
/// <b>Another edition's barcode names that edition, so it is the last resort
/// and counts only under the same title.</b> The page shows <i>Sixteen Tons</i>
/// as its 1960 LP, which has none, while the shop sells the 2017 digital
/// edition MusicBrainz lists beside it; the year is not asked, since the
/// barcode already says which record. Without the title, <i>Bad</i> takes the
/// sleeve of <i>Bad 25th Anniversary</i>, an edition of the same album.
///
/// <b>The billing is the whole credit line or any one name on it.</b>
/// MusicBrainz bills Haitink's Mahler box "Gustav Mahler; Royal Concertgebouw
/// Orchestra. Bernard Haitink" and the shop bills Bernard Haitink alone. A name
/// that is only on the line still has to come with the title and the year.
///
/// One rule for the cover fallback and for finding the album a download would
/// replace; it was written for the first and is generic over the album type so
/// neither copies it.
/// </remarks>
public static class AlbumMatch
{
    public static T? Find<T>(
        IReadOnlyList<T> albums,
        Func<T, AlbumKey> keyOf,
        string title,
        string? artist,
        IReadOnlyCollection<string> credited,
        int? year,
        string? barcode,
        IReadOnlyCollection<string?> editions,
        out string how)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(albums);
        ArgumentNullException.ThrowIfNull(keyOf);

        if (Barcodes.Normalise(barcode) is { } wanted)
        {
            foreach (var album in albums)
            {
                if (Barcodes.Normalise(keyOf(album).Barcode) == wanted)
                {
                    how = "barcode";
                    return album;
                }
            }
        }

        how = "title";

        // No credit line is nothing to check a title against. A search for a
        // bare title matches a compilation by somebody else as readily as the
        // record, and there is nothing here able to tell them apart.
        if (!string.IsNullOrWhiteSpace(artist))
        {
            var names = credited
                .Prepend(artist)
                .Select(ArtistNameMatch.Normalise)
                .Where(name => name.Length > 0)
                .ToHashSet(StringComparer.Ordinal);

            foreach (var album in albums)
            {
                var key = keyOf(album);

                if (key.Artist is not { } billed) continue;

                if (!names.Contains(ArtistNameMatch.Normalise(billed))) continue;

                if (ReleaseTitleMatch.IsSameRecord(key.Title, Year(key.ReleaseDate), title, year)) return album;
            }
        }

        how = "another edition's barcode";

        var others = editions.Select(Barcodes.Normalise).OfType<string>().ToHashSet(StringComparer.Ordinal);

        return albums.FirstOrDefault(album =>
        {
            var key = keyOf(album);

            return Barcodes.Normalise(key.Barcode) is { } upc
                && others.Contains(upc)
                && ReleaseTitleMatch.IsSameRecord(key.Title, null, title, null);
        });
    }

    /// <summary>The year out of a <c>YYYY-MM-DD</c>, or null.</summary>
    /// <remarks>
    /// Partial dates stay partial — the provider rule this codebase states for
    /// MusicBrainz holds for a shop too. Only the year is ever compared here, so
    /// only the year is read, and a date in any other shape reads as "they did
    /// not say" rather than as a parse failure. Silence does not veto a match;
    /// see <see cref="ReleaseTitleMatch.YearsAgree"/>.
    /// </remarks>
    public static int? Year(string? releaseDate) =>
        releaseDate is { Length: >= 4 } date
        && int.TryParse(date.AsSpan(0, 4), out var year)
        && year is > 1000 and < 3000
            ? year
            : null;
}
