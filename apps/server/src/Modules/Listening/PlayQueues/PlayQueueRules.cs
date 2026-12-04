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
        if (queue.CurrentIndex is not { } currentAt || shown.Count == 0)
        {
            return new PlayQueueState(shown, CurrentIndex: null, PositionMilliseconds: 0);
        }

        // As many shown songs come before the current one as its place among the shown.
        var shownBefore = queue.SongIds.Take(currentAt).Count(isShown);
        return isShown(queue.SongIds[currentAt])
            ? queue with { SongIds = shown, CurrentIndex = shownBefore }
            : new PlayQueueState(shown, Math.Min(shownBefore, shown.Count - 1), PositionMilliseconds: 0);
    }
}
