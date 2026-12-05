using Fonoteca.Library.Similarity;
using Fonoteca.OpenSubsonic.Annotation;
using Fonoteca.OpenSubsonic.Media;
using Fonoteca.OpenSubsonic.Protocol;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Fonoteca.OpenSubsonic.Similarity;

/// <summary>The <c>sonicSimilarity</c> extension.</summary>
public static class SonicEndpoints
{
    private const int DefaultSimilar = 10;
    private const int DefaultPath = 25;
    private const int MaximumCount = 500;

    // A path holds its start and its end.
    private const int ShortestPath = 2;

    // What the spec gives where a server cannot say.
    private const double NoSimilarity = -1;

    public static void MapSonicEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapSubsonic("getSonicSimilarTracks", GetSimilarAsync);
        endpoints.MapSubsonic("findSonicPath", FindPathAsync);
    }

    private static async Task<SubsonicPayload?> GetSimilarAsync(SubsonicCall call)
    {
        var id = call.Parameters.Require("id");
        var count = call.Parameters.FindCount("count", DefaultSimilar, MaximumCount);
        var songs = await Similarity(call).FindSimilarAsync(id, count, call.Scope, call.CancellationToken)
            .ConfigureAwait(false);
        return await MatchesAsync(call, songs).ConfigureAwait(false);
    }

    private static async Task<SubsonicPayload?> FindPathAsync(SubsonicCall call)
    {
        var start = call.Parameters.Require("startSongId");
        var end = call.Parameters.Require("endSongId");
        var count = Math.Max(ShortestPath, call.Parameters.FindCount("count", DefaultPath, MaximumCount));
        var songs = await Similarity(call).FindPathAsync(start, end, count, call.Scope, call.CancellationToken)
            .ConfigureAwait(false);
        return await MatchesAsync(call, songs).ConfigureAwait(false);
    }

    private static async Task<SubsonicPayload?> MatchesAsync(SubsonicCall call, IReadOnlyList<SimilarSong>? songs)
    {
        if (songs is null)
        {
            throw SubsonicException.NotFound("Song");
        }

        var marks = await AccountMarks.ReadAsync(call).ConfigureAwait(false);
        return new("sonicMatch", songs.Select(found => new SonicMatch
        {
            Entry = SongMapping.ToChild(found.Song, marks),

            // JSON has no word for NaN or infinity.
            Similarity = double.IsFinite(found.Similarity) && found.Similarity >= 0 ? Math.Min(found.Similarity, 1) : NoSimilarity,
        }).ToList());
    }

    private static ISonicSimilarity Similarity(SubsonicCall call) =>
        call.Services.GetRequiredService<ISonicSimilarity>();
}
