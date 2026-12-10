namespace Fonoteca.Sdk;

/// <summary>A service that knows something about music Fonoteca can show: an artist's biography, an album's notes.</summary>
public interface IFactSource
{
    /// <summary>Null where it has nothing to say. Throws <see cref="FactSourceUnavailableException"/> where it could not be asked.</summary>
    Task<FactAnswer?> AskAboutArtistAsync(Guid musicBrainzArtistId, CancellationToken cancellationToken);

    /// <param name="musicBrainzReleaseId">The release's, as the library names it.</param>
    Task<FactAnswer?> AskAboutAlbumAsync(Guid musicBrainzReleaseId, CancellationToken cancellationToken);
}

/// <summary>Both are for a person: <see cref="Text"/> as plain text, <see cref="Url"/> the page it is from.</summary>
public sealed record FactAnswer(string? Text, string? Url);

public sealed class FactSourceUnavailableException(string message, Exception? inner = null) : Exception(message, inner);
