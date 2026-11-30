using System.Globalization;
using Fonoteca.Domain.Abstractions;
using Fonoteca.Providers.Qobuz;

namespace Fonoteca.Provider.Qobuz;

/// <summary>Serves a track's bytes, one request to Qobuz at a time and never faster than the configured delay.</summary>
internal sealed class QobuzTracks(QobuzClient qobuz, QobuzSettings settings, TimeProvider time) : IDisposable
{
    private readonly SemaphoreSlim _one = new(1, 1);
    private DateTimeOffset _lastAsked = DateTimeOffset.MinValue;

    /// <summary>The signed URL Qobuz gave for this track, or why it will not serve it.</summary>
    public async Task<QobuzTrackAudio> AudioAsync(string trackId, CancellationToken cancellationToken)
    {
        if (!long.TryParse(trackId, NumberStyles.None, CultureInfo.InvariantCulture, out var id))
        {
            return QobuzTrackAudio.Unavailable($"'{trackId}' is not a Qobuz track id.");
        }

        await _one.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            var wait = _lastAsked + TimeSpan.FromMilliseconds(settings.TrackDelayMs) - time.GetUtcNow();
            if (wait > TimeSpan.Zero) await Task.Delay(wait, cancellationToken).ConfigureAwait(false);

            _lastAsked = time.GetUtcNow();

            return await qobuz.GetTrackFileUrlAsync(id, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _one.Release();
        }
    }

    public Task<HttpResponseMessage> OpenAsync(Uri url, CancellationToken cancellationToken) =>
        qobuz.OpenAudioAsync(url, cancellationToken);

    public void Dispose() => _one.Dispose();

    public static IResult Problem(ProviderException cause) =>
        Results.Problem(
            cause.Message,
            statusCode: cause is ProviderUnavailableException
                ? StatusCodes.Status503ServiceUnavailable
                : StatusCodes.Status400BadRequest,
            title: $"{cause.Provider} could not answer");
}
