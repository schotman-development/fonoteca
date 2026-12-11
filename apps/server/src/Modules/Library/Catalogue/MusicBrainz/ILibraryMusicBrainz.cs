using Fonoteca.Library.Browsing;

namespace Fonoteca.Library.Catalogue.MusicBrainz;

/// <summary>
/// What MusicBrainz adds to the artists and albums the library holds, asked by the id the files state. It
/// answers an id the caller may see and nothing for one it may not; MusicBrainz failing is an answer's
/// <see cref="MusicBrainzState.Unavailable"/>, never an error, so the page shows what the library knows.
/// </summary>
public interface ILibraryMusicBrainz
{
    /// <summary>Null where the caller may see no such artist.</summary>
    Task<ArtistFactsAnswer?> FindArtistFactsAsync(string artistId, MusicScope scope, CancellationToken cancellationToken);

    /// <param name="wanted">What the caller wants, which the library does not know; only what is by this artist counts.</param>
    Task<DiscographyAnswer?> FindDiscographyAsync(
        string artistId,
        MusicScope scope,
        IReadOnlyCollection<WantedRelease> wanted,
        CancellationToken cancellationToken);

    /// <summary>Null where the caller may see no such album.</summary>
    Task<EditionsAnswer?> FindEditionsAsync(string albumId, MusicScope scope, CancellationToken cancellationToken);
}

/// <summary>An album by an artist, both as typed; compared as the library folds names.</summary>
public sealed record WantedRelease(string Artist, string Title);
