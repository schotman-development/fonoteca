namespace Fonoteca.Listening.PlayQueues;

public static class PlayQueueRules
{
    /// <summary>
    /// The queue with only the songs <paramref name="isShown"/> accepts. Where the current song is
    /// not one of them, the next one after it takes its place, else the last one before it, from
    /// its start.
    /// </summary>
    public static PlayQueueState ShownBy(this PlayQueueState queue, Func<string, bool> isShown)
    {
        var shown = queue.SongIds.Where(isShown).ToList();
        if (queue.CurrentSongId is { } current && shown.Contains(current))
        {
            return queue with { SongIds = shown };
        }

        var currentAt = queue.SongIds.TakeWhile(songId => songId != queue.CurrentSongId).Count();
        var replacement = queue.SongIds.Skip(currentAt + 1).FirstOrDefault(isShown)
            ?? queue.SongIds.Take(currentAt).LastOrDefault(isShown);
        return new PlayQueueState(shown, replacement, PositionMilliseconds: 0);
    }
}
