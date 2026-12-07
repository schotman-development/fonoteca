using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Fonoteca.Insights.Sources;

/// <summary>A service could not be asked, or answered what cannot be read. Nothing is to be kept of it.</summary>
internal sealed class SourceUnavailableException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// Every call to another service: one at a time per host and a gap between them, which is all
/// MusicBrainz and ListenBrainz ask of a client, with the User-Agent they require.
/// </summary>
internal sealed class OutsideHttp(HttpClient client, TimeSpan gap) : IDisposable
{
    private readonly ConcurrentDictionary<string, Gate> _gates = new();

    public void Dispose()
    {
        foreach (var gate in _gates.Values)
        {
            gate.Dispose();
        }
    }

    /// <summary>The answer as JSON; null where the service says there is no such thing.</summary>
    public async Task<JsonNode?> GetJsonAsync(Uri address, CancellationToken cancellationToken)
    {
        await _gates.GetOrAdd(address.Host, _ => new Gate(gap)).WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            using var response = await client.GetAsync(address, cancellationToken).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return null;
            }

            // The address carries an id and nothing a person would not want in a log, but a body may.
            if (!response.IsSuccessStatusCode)
            {
                throw new SourceUnavailableException($"{address.Host} answered {(int)response.StatusCode}.");
            }

            var text = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            return JsonNode.Parse(text);
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException
            || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            throw new SourceUnavailableException($"{address.Host} could not be read.", exception);
        }
    }

    private sealed class Gate(TimeSpan gap) : IDisposable
    {
        private readonly SemaphoreSlim _one = new(1);
        private long _nextAt;

        public void Dispose() => _one.Dispose();

        /// <summary>Returns once the gap since the last caller has passed; the gap runs from when it returns.</summary>
        public async Task WaitAsync(CancellationToken cancellationToken)
        {
            await _one.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var wait = Stopwatch.GetElapsedTime(Stopwatch.GetTimestamp(), _nextAt);
                if (wait > TimeSpan.Zero)
                {
                    await Task.Delay(wait, cancellationToken).ConfigureAwait(false);
                }

                _nextAt = Stopwatch.GetTimestamp() + (long)(gap.TotalSeconds * Stopwatch.Frequency);
            }
            finally
            {
                _one.Release();
            }
        }
    }
}
