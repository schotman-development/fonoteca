namespace Fonoteca.Library.Scan;

/// <summary>
/// Who is one artist: the MusicBrainz id where the tags state one, else the name without case and
/// accents. A name without an id is the tagged artist's where exactly one tagged artist has it.
/// </summary>
internal sealed class ArtistNames
{
    private readonly Dictionary<string, string> _onlyIdByName;

    public ArtistNames(IEnumerable<NamedArtist> everybody) =>
        _onlyIdByName = everybody
            .Where(artist => artist.MusicBrainzId is not null)
            .GroupBy(artist => Text.Fold(artist.Name), artist => artist.MusicBrainzId!.ToLowerInvariant())
            .Where(named => named.Distinct().Count() == 1)
            .ToDictionary(named => named.Key, named => named.First());

    public string IdOf(NamedArtist artist) =>
        MusicBrainzIdOf(artist) is { } known
            ? "ar-" + Text.Hash("musicbrainz", known)
            : "ar-" + Text.Hash("name", Text.Fold(artist.Name));

    public string? MusicBrainzIdOf(NamedArtist artist) =>
        artist.MusicBrainzId?.ToLowerInvariant() ?? _onlyIdByName.GetValueOrDefault(Text.Fold(artist.Name));
}
