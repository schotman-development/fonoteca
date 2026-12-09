using System.Net;

namespace Fonoteca.Acquisition.Download;

/// <summary>A provider could not do what was asked; <see cref="Exception.Message"/> is words for a person.</summary>
/// <param name="status">What the provider answered, null where it did not answer at all.</param>
public sealed class ProviderException(string message, HttpStatusCode? status = null, Exception? inner = null)
    : Exception(message, inner)
{
    public HttpStatusCode? Status { get; } = status;

    /// <summary>A refusal that will not change for the next track: a bad credential, a bad request.</summary>
    public bool StopsTheAlbum => Status is { } code && (int)code is >= 400 and < 500 && code != HttpStatusCode.NotFound;
}
