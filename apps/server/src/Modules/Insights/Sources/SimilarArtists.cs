using System.Text.Json.Nodes;

namespace Fonoteca.Insights.Sources;

/// <summary>The artists ListenBrainz's listeners play along with an artist.</summary>
internal sealed class SimilarArtists(OutsideHttp http, Uri baseAddress, string algorithm)
{
    private const int MostKept = 100;

    public async Task<IReadOnlyList<SimilarArtistFact>> FindAsync(Guid artistId, CancellationToken cancellationToken)
    {
        var answer = await http.GetJsonAsync(
                new Uri(
                    baseAddress,
                    $"similar-artists/json?artist_mbids={artistId}&algorithm={Uri.EscapeDataString(algorithm)}"),
                cancellationToken)
            .ConfigureAwait(false);
        return (answer as JsonArray ?? [])
            .Select(entry => (Id: (string?)entry?["artist_mbid"], Name: (string?)entry?["name"], Score: (double?)entry?["score"]))
            .Where(entry => Guid.TryParse(entry.Id, out var id) && id != artistId && !string.IsNullOrWhiteSpace(entry.Name))
            .OrderByDescending(entry => entry.Score ?? 0)
            .Take(MostKept)
            .Select(entry => new SimilarArtistFact(Guid.Parse(entry.Id!).ToString(), Texts.Clean(entry.Name)!))
            .ToList();
    }
}
