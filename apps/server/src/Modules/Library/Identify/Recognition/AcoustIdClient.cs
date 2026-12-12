using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json.Serialization;

namespace Fonoteca.Library.Identify.Recognition;

/// <summary>
/// AcoustID answers identity and MusicBrainz answers metadata, so only recording ids are asked for.
/// Any failure to get an answer throws: a lookup that did not happen must not become "no match".
/// </summary>
internal sealed class AcoustIdClient(HttpClient http, string apiKey)
{
    public async Task<IReadOnlyList<AcoustIdCluster>> LookupAsync(Fingerprint fingerprint, CancellationToken cancellationToken)
    {
        var query = new Dictionary<string, string>
        {
            ["client"] = apiKey,
            ["meta"] = "recordingids sources",
            ["format"] = "json",
            ["duration"] = fingerprint.DurationSeconds.ToString(CultureInfo.InvariantCulture),
            ["fingerprint"] = fingerprint.Value,
        };

        // The fingerprint is far longer than a URL allows, so it travels in the body.
        using var response = await http.PostAsync("lookup", new FormUrlEncodedContent(query), cancellationToken).ConfigureAwait(false);
        var answer = await response.Content.ReadFromJsonAsync<Answer>(cancellationToken).ConfigureAwait(false);
        if (answer?.Status != "ok")
        {
            throw new HttpRequestException(
                $"AcoustID refused the lookup ({(int)response.StatusCode}): {answer?.Error?.Message ?? "no reason given"}.");
        }

        return [.. (answer.Results ?? []).Select(result => new AcoustIdCluster(
            result.Score,
            [.. (result.Recordings ?? []).Select(recording => new AcoustIdRecording(recording.Id, recording.Sources))]))];
    }

    private sealed record Answer(string? Status, ErrorBody? Error, List<ResultBody>? Results);

    private sealed record ErrorBody(string? Message);

    private sealed record ResultBody(double Score, List<RecordingBody>? Recordings);

    private sealed record RecordingBody(string Id, [property: JsonPropertyName("sources")] int Sources);
}
