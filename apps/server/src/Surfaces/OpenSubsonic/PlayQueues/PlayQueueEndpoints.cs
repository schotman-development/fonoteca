using Fonoteca.Library.Lists;
using Fonoteca.Listening.PlayQueues;
using Fonoteca.OpenSubsonic.Annotation;
using Fonoteca.OpenSubsonic.Media;
using Fonoteca.OpenSubsonic.Protocol;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Fonoteca.OpenSubsonic.PlayQueues;

/// <summary>
/// The caller's play queue, told by the current song's id or, for the <c>indexBasedQueue</c>
/// extension, by its place. Both are one queue. The spec files these under Bookmarks, whose other
/// methods are not wanted. A save is never refused for its songs or its <c>current</c>.
/// </summary>
public static class PlayQueueEndpoints
{
    public static void MapPlayQueueEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapSubsonic("getPlayQueue", GetPlayQueueAsync);
        endpoints.MapSubsonic("getPlayQueueByIndex", GetPlayQueueByIndexAsync);
        endpoints.MapSubsonic("savePlayQueue", SavePlayQueueAsync);
        endpoints.MapSubsonic("savePlayQueueByIndex", SavePlayQueueByIndexAsync);
    }

    private static async Task<SubsonicPayload?> GetPlayQueueAsync(SubsonicCall call)
    {
        var queue = await ReadAsync(call).ConfigureAwait(false);
        return new("playQueue", new PlayQueue
        {
            Current = queue.State.CurrentSongId,
            Position = Position(queue.State),
            Username = call.Account.Username,
            Changed = queue.Changed,
            ChangedBy = queue.ChangedBy,
            Entry = queue.Entries,
        });
    }

    private static async Task<SubsonicPayload?> GetPlayQueueByIndexAsync(SubsonicCall call)
    {
        var queue = await ReadAsync(call).ConfigureAwait(false);
        return new("playQueueByIndex", new PlayQueueByIndex
        {
            CurrentIndex = queue.State.CurrentIndex,
            Position = Position(queue.State),
            Username = call.Account.Username,
            Changed = queue.Changed,
            ChangedBy = queue.ChangedBy,
            Entry = queue.Entries,
        });
    }

    private static Task<SubsonicPayload?> SavePlayQueueAsync(SubsonicCall call)
    {
        var songIds = call.Parameters.FindAll("id");
        var named = call.Parameters.Find("current");

        // No current, or one that is not in the queue, is the first song.
        var found = songIds.TakeWhile(songId => songId != named).Count();
        int? currentIndex = songIds.Count == 0 ? null : found < songIds.Count ? found : 0;
        return SaveAsync(call, songIds, currentIndex);
    }

    private static Task<SubsonicPayload?> SavePlayQueueByIndexAsync(SubsonicCall call)
    {
        var songIds = call.Parameters.FindAll("id");
        return SaveAsync(call, songIds, songIds.Count == 0 ? null : RequireIndex(call.Parameters, songIds.Count));
    }

    // The spec names error 10 for an index that is missing or outside the queue.
    private static int RequireIndex(SubsonicParameters parameters, int songCount) =>
        parameters.FindNumber("currentIndex") is { } index && index >= 0 && index < songCount
            ? index
            : throw SubsonicException.MissingParameter("currentIndex");

    private static async Task<SubsonicPayload?> SaveAsync(
        SubsonicCall call,
        IReadOnlyList<string> songIds,
        int? currentIndex)
    {
        var position = currentIndex is null ? 0 : ReadPosition(call.Parameters);
        var queue = new PlayQueueState(songIds, currentIndex, position);
        await Store(call)
            .SaveAsync(call.Account, queue, call.Parameters.RequireText("c"), call.CancellationToken)
            .ConfigureAwait(false);
        return null;
    }

    private static async Task<ShownQueue> ReadAsync(SubsonicCall call)
    {
        var saved = await Store(call).FindAsync(call.Account, call.CancellationToken).ConfigureAwait(false);
        var songIds = saved?.State.SongIds ?? [];
        var found = await call.Services.GetRequiredService<ILibraryLists>()
            .FindSongsAsync(songIds.Distinct().ToList(), call.Scope, call.CancellationToken)
            .ConfigureAwait(false);
        var songs = found.ToDictionary(song => song.Id);
        var state = saved?.State.ShownBy(songs.ContainsKey) ?? new PlayQueueState([], null, 0);
        var marks = await AccountMarks.ReadAsync(call).ConfigureAwait(false);

        return new ShownQueue(
            state,
            // The spec requires both of a queue never saved too; Navidrome answers the year 1.
            saved?.Changed ?? DateTimeOffset.MinValue,
            saved?.ChangedBy ?? string.Empty,
            state.SongIds.Select(id => SongMapping.ToChild(songs[id], marks)).ToList());
    }

    private static long? Position(PlayQueueState state) =>
        state.CurrentIndex is null ? null : state.PositionMilliseconds;

    // No position, or one that is no count of milliseconds, is the start of the song.
    private static long ReadPosition(SubsonicParameters parameters) =>
        Math.Max(0, parameters.FindLongNumber("position") ?? 0);

    private static IPlayQueues Store(SubsonicCall call) => call.Services.GetRequiredService<IPlayQueues>();

    private sealed record ShownQueue(
        PlayQueueState State,
        DateTimeOffset Changed,
        string ChangedBy,
        IReadOnlyList<Child> Entries);
}
