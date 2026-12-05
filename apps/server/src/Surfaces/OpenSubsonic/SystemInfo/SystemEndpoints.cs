using Fonoteca.OpenSubsonic.Protocol;
using Microsoft.AspNetCore.Routing;

namespace Fonoteca.OpenSubsonic.SystemInfo;

public sealed record License(bool Valid)
{
    public string? Email { get; init; }
    public DateTimeOffset? LicenseExpires { get; init; }
    public DateTimeOffset? TrialExpires { get; init; }
}

public sealed record TokenInfo(string Username);

public sealed record OpenSubsonicExtension(string Name, IReadOnlyList<int> Versions);

/// <summary>The spec's System category.</summary>
public static class SystemEndpoints
{
    // Only what is served. A client believes this list.
    private static readonly OpenSubsonicExtension[] Extensions =
    [
        new("apiKeyAuthentication", [1]),
        new("formPost", [1]),
        new("indexBasedQueue", [1]),
        new("playbackReport", [1]),
        new("songLyrics", [1, 2]),
        new("sonicSimilarity", [1]),
        new("topSongsByArtistId", [1]),
        new("transcodeOffset", [1]),
        new("transcoding", [1]),
    ];

    public static void MapSystemEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapSubsonic("ping", _ => Respond(null));
        endpoints.MapSubsonic("getLicense", _ => Respond(new("license", new License(Valid: true))));
        endpoints.MapSubsonic(
            "tokenInfo",
            call => Respond(new("tokenInfo", new TokenInfo(call.Account.Username))));
        endpoints.MapPublicSubsonic(
            "getOpenSubsonicExtensions",
            () => new("openSubsonicExtensions", Extensions));
    }

    private static Task<SubsonicPayload?> Respond(SubsonicPayload? payload) => Task.FromResult(payload);
}
