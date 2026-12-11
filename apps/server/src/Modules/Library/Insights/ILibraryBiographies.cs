using Fonoteca.Library.Browsing;

namespace Fonoteca.Library.Insights;

/// <summary>
/// The text written about an artist and where it is from, apart from similar artists, which cost a sonic
/// search that a biography page does not want.
/// </summary>
public interface ILibraryBiographies
{
    /// <summary>Null where the caller may see no such artist; empty where nothing is written.</summary>
    Task<ArtistBiography?> FindAsync(string artistId, MusicScope scope, CancellationToken cancellationToken);
}

/// <param name="Url">The page the text is from, where there is one.</param>
public sealed record ArtistBiography(string? Text, string? Url)
{
    private const string WikipediaLicence = "CC BY-SA 4.0";
    private const string MusicBrainzLicence = "CC BY-NC-SA 3.0";

    /// <summary>
    /// Where the text is from and under what licence, as a page must print it. A text with no page is
    /// MusicBrainz's own note; a page of a host not known has no licence stated rather than a guessed one.
    /// </summary>
    public BiographySource? Source =>
        Text is null ? null
        : Url is null ? new BiographySource("MusicBrainz", null, MusicBrainzLicence)
        : Uri.TryCreate(Url, UriKind.Absolute, out var page) ? SourceOf(page)
        : null;

    private BiographySource SourceOf(Uri page) =>
        page.Host.EndsWith("wikipedia.org", StringComparison.OrdinalIgnoreCase) ? new("Wikipedia", Url, WikipediaLicence)
        : page.Host.EndsWith("musicbrainz.org", StringComparison.OrdinalIgnoreCase) ? new("MusicBrainz", Url, MusicBrainzLicence)
        : new(page.Host, Url, null);
}

public sealed record BiographySource(string Name, string? Url, string? Licence);
