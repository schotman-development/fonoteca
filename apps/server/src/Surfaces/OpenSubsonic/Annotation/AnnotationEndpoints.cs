using System.Globalization;
using Fonoteca.Library.Lists;
using Fonoteca.Listening.Accounts;
using Fonoteca.Listening.Hearts;
using Fonoteca.Listening.Plays;
using Fonoteca.OpenSubsonic.Protocol;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Fonoteca.OpenSubsonic.Annotation;

/// <summary>
/// The spec's Media annotation category, with <c>reportPlayback</c> of the <c>playbackReport</c>
/// extension. Everything a request asks for is checked before any of it is recorded.
/// </summary>
public static class AnnotationEndpoints
{
    private const int HighestRating = 5;

    public static void MapAnnotationEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapSubsonic("star", StarAsync);
        endpoints.MapSubsonic("unstar", UnstarAsync);
        endpoints.MapSubsonic("setRating", SetRatingAsync);
        endpoints.MapSubsonic("scrobble", ScrobbleAsync);
        endpoints.MapSubsonic("reportPlayback", ReportPlaybackAsync);
    }

    private static async Task<SubsonicPayload?> StarAsync(SubsonicCall call)
    {
        var parameters = call.Parameters;
        var targets = await AnnotationTargets
            .HeldAsync(call, parameters.FindAll("id"), parameters.FindAll("albumId"), parameters.FindAll("artistId"))
            .ConfigureAwait(false);
        await Hearts(call).AddAsync(call.Account, targets, call.CancellationToken).ConfigureAwait(false);
        return null;
    }

    private static async Task<SubsonicPayload?> UnstarAsync(SubsonicCall call)
    {
        var parameters = call.Parameters;
        var targets = await AnnotationTargets
            .GivenAsync(call, parameters.FindAll("id"), parameters.FindAll("albumId"), parameters.FindAll("artistId"))
            .ConfigureAwait(false);
        await Hearts(call).RemoveAsync(call.Account, targets, call.CancellationToken).ConfigureAwait(false);
        return null;
    }

    private static async Task<SubsonicPayload?> SetRatingAsync(SubsonicCall call)
    {
        call.Demand(AccountRoles.Comment);
        string[] ids = [call.Parameters.Require("id")];
        var rating = call.Parameters.RequireNumber("rating");
        if (rating is < 0 or > HighestRating)
        {
            throw new SubsonicException(SubsonicErrorCode.Generic, $"Rating must be from 0 to {HighestRating}.");
        }

        var targets = rating == 0
            ? await AnnotationTargets.GivenAsync(call, ids, [], []).ConfigureAwait(false)
            : await AnnotationTargets.HeldAsync(call, ids, [], []).ConfigureAwait(false);
        await call.Services.GetRequiredService<IRatings>()
            .SetAsync(call.Account, targets, rating, call.CancellationToken)
            .ConfigureAwait(false);
        return null;
    }

    private static async Task<SubsonicPayload?> ScrobbleAsync(SubsonicCall call)
    {
        var parameters = call.Parameters;
        parameters.Require("id");
        var ids = parameters.FindAll("id");
        var isSubmission = parameters.FindFlag("submission") ?? true;
        var times = ReadTimes(parameters, ids.Count);

        var found = await call.Services.GetRequiredService<ILibraryLists>()
            .FindSongsAsync(ids.Distinct().ToList(), call.Scope, call.CancellationToken)
            .ConfigureAwait(false);
        var songs = found.ToDictionary(song => song.Id);
        if (!ids.All(songs.ContainsKey))
        {
            throw SubsonicException.NotFound("Song");
        }

        var history = call.Services.GetRequiredService<IPlayHistory>();
        if (!isSubmission)
        {
            // A player plays one song at a time, so only the first can be the one it is playing.
            var song = songs[ids[0]];
            await history
                .StartPlayingAsync(call.Account, song.Id, song.Duration, parameters.RequireText("c"), call.CancellationToken)
                .ConfigureAwait(false);
            return null;
        }

        var now = call.Services.GetRequiredService<TimeProvider>().GetUtcNow();
        var plays = ids
            .Select((id, place) => new Play(id, songs[id].AlbumId, times.Count > 0 ? times[place] : now))
            .ToList();
        await history.RecordAsync(call.Account, plays, call.CancellationToken).ConfigureAwait(false);
        return null;
    }

    private static async Task<SubsonicPayload?> ReportPlaybackAsync(SubsonicCall call)
    {
        var parameters = call.Parameters;
        var songId = parameters.Require("mediaId");
        RequireSongMedia(parameters);
        var timeline = PlaybackParameters.ReadTimeline(parameters);
        var isScrobbleIgnored = parameters.FindFlag("ignoreScrobble") ?? false;
        var playerName = parameters.RequireText("c");

        var found = await call.Services.GetRequiredService<ILibraryLists>()
            .FindSongsAsync([songId], call.Scope, call.CancellationToken)
            .ConfigureAwait(false);
        var song = found.Count > 0 ? found[0] : throw SubsonicException.NotFound("Song");

        var report = new PlaybackReport(song.Id, song.AlbumId, song.Duration, playerName, timeline, isScrobbleIgnored);
        await call.Services.GetRequiredService<IPlayHistory>()
            .ReportPlaybackAsync(call.Account, report, call.CancellationToken)
            .ConfigureAwait(false);
        return null;
    }

    // The library holds no podcasts, so no id names one.
    private static void RequireSongMedia(SubsonicParameters parameters)
    {
        switch (parameters.Require("mediaType"))
        {
            case "song":
                return;
            case "podcast":
                throw SubsonicException.NotFound("Podcast");
            default:
                throw new SubsonicException(SubsonicErrorCode.Generic, "mediaType must be song or podcast.");
        }
    }

    // Times are matched to ids by place, so there are as many of one as of the other, or none.
    private static List<DateTimeOffset> ReadTimes(SubsonicParameters parameters, int songCount)
    {
        var times = parameters.FindAll("time");
        if (times.Count > 0 && times.Count != songCount)
        {
            throw new SubsonicException(SubsonicErrorCode.Generic, "There must be one time for each id, or none.");
        }

        return times.Select(ReadTime).ToList();
    }

    private static DateTimeOffset ReadTime(string text) =>
        long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var milliseconds)
        && milliseconds <= DateTimeOffset.MaxValue.ToUnixTimeMilliseconds()
            ? DateTimeOffset.FromUnixTimeMilliseconds(milliseconds)
            : throw new SubsonicException(SubsonicErrorCode.Generic, "Parameter is not a time: time");

    private static IHearts Hearts(SubsonicCall call) => call.Services.GetRequiredService<IHearts>();
}
