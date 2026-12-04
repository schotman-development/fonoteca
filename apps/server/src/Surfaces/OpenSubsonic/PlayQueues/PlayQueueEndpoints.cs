using System.Globalization;
using Fonoteca.Library.Lists;
using Fonoteca.Listening.PlayQueues;
using Fonoteca.OpenSubsonic.Annotation;
using Fonoteca.OpenSubsonic.Media;
using Fonoteca.OpenSubsonic.Protocol;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Fonoteca.OpenSubsonic.PlayQueues;

/// <summary>
/// The caller's play queue. The spec files these two under Bookmarks, whose other methods are not
/// wanted. A save is never refused for its songs or its <c>current</c>.
/// </summary>
public static class PlayQueueEndpoints
{
    public static void MapPlayQueueEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapSubsonic("getPlayQueue", GetPlayQueueAsync);
        endpoints.MapSubsonic("savePlayQueue", SavePlayQueueAsync);
    }

    private static async Task<SubsonicPayload?> GetPlayQueueAsync(SubsonicCall call)
    {
        var saved = await Store(call).FindAsync(call.Account, call.CancellationToken).ConfigureAwait(false);
        var songIds = saved?.State.SongIds ?? [];
        var found = await call.Services.GetRequiredService<ILibraryLists>()
            .FindSongsAsync(songIds.Distinct().ToList(), call.Scope, call.CancellationToken)
            .ConfigureAwait(false);
        var songs = found.ToDictionary(song => song.Id);
        var shown = saved?.State.ShownBy(songs.ContainsKey);
        var marks = await AccountMarks.ReadAsync(call).ConfigureAwait(false);

        return new("playQueue", new PlayQueue
        {
            Current = shown?.CurrentSongId,
            Position = shown?.CurrentSongId is null ? null : shown.PositionMilliseconds,
            Username = call.Account.Username,
            // The spec requires both of a queue never saved too; Navidrome answers the year 1.
            Changed = saved?.Changed ?? DateTimeOffset.MinValue,
            ChangedBy = saved?.ChangedBy ?? string.Empty,
            Entry = shown?.SongIds.Select(id => SongMapping.ToChild(songs[id], marks)).ToList() ?? [],
        });
    }

    private static async Task<SubsonicPayload?> SavePlayQueueAsync(SubsonicCall call)
    {
        var parameters = call.Parameters;
        var songIds = parameters.FindAll("id");
        var current = parameters.Find("current") is { } named && songIds.Contains(named)
            ? named
            : songIds is [var first, ..] ? first : null;
        var queue = new PlayQueueState(songIds, current, current is null ? 0 : ReadPosition(parameters));

        await Store(call)
            .SaveAsync(call.Account, queue, parameters.Require("c"), call.CancellationToken)
            .ConfigureAwait(false);
        return null;
    }

    // No position, or one that is no count of milliseconds, is the start of the song.
    private static long ReadPosition(SubsonicParameters parameters) =>
        long.TryParse(parameters.Find("position"), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var at)
            ? Math.Max(0, at)
            : 0;

    private static IPlayQueues Store(SubsonicCall call) => call.Services.GetRequiredService<IPlayQueues>();
}
