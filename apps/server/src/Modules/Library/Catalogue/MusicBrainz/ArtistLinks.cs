using Fonoteca.Sdk.MusicBrainz;

namespace Fonoteca.Library.Catalogue.MusicBrainz;

/// <summary>Which group of the biography page a MusicBrainz URL relation belongs to, by its type.</summary>
public static class ArtistLinks
{
    public const string Other = "Other";

    private static readonly Dictionary<string, string> KindOfType = new(StringComparer.OrdinalIgnoreCase)
    {
        ["official homepage"] = "Official",
        ["social network"] = "Social",
        ["youtube"] = "Social",
        ["myspace"] = "Social",
        ["blog"] = "Social",
        ["video channel"] = "Social",
        ["streaming music"] = "Streaming",
        ["free streaming"] = "Streaming",
        ["purchase for download"] = "Buy",
        ["purchase for mail-order"] = "Buy",
        ["bandcamp"] = "Buy",
        ["discogs"] = "Databases",
        ["allmusic"] = "Databases",
        ["wikidata"] = "Databases",
        ["wikipedia"] = "Databases",
        ["secondhandsongs"] = "Databases",
        ["setlistfm"] = "Databases",
        ["viaf"] = "Databases",
        ["imdb"] = "Databases",
        ["lyrics"] = "Lyrics",
        ["songkick"] = "Concerts",
        ["bandsintown"] = "Concerts",
        ["image"] = "Images",
    };

    // MusicBrainz types a link by what it is for, not where it goes: Genius, Last.fm and Ticketmaster all come
    // as generic types, so the address decides where the type does not.
    private static readonly (string Host, string Kind)[] KindOfHost =
    [
        ("setlist.fm", "Concerts"),
        ("ticketmaster.", "Concerts"),
        ("genius.com", "Lyrics"),
        ("musixmatch.com", "Lyrics"),
        ("last.fm", "Databases"),
        ("rateyourmusic.com", "Databases"),
        ("whosampled.com", "Databases"),
        ("commons.wikimedia.org", "Images"),
    ];

    public static ArtistLink Of(MusicBrainzLink link) =>
        new(KindOf(link), link.Type, link.Url, link.Ended);

    private static string KindOf(MusicBrainzLink link)
    {
        if (KindOfType.TryGetValue(link.Type, out var kind))
        {
            return kind;
        }

        var host = Uri.TryCreate(link.Url, UriKind.Absolute, out var address) ? address.Host : "";
        return KindOfHost.FirstOrDefault(known => host.Contains(known.Host, StringComparison.OrdinalIgnoreCase)).Kind ?? Other;
    }
}
