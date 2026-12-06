using System.Collections.Concurrent;
using System.Threading.Channels;

namespace Fonoteca.Listening.ListenBrainz;

/// <summary>
/// What wakes the relay: a play kept, or a song a player has started. Nothing else does, so nothing polls.
/// </summary>
internal sealed class ListenBrainzSignal
{
    private readonly Channel<bool> _woken = Channel.CreateBounded<bool>(
        new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });

    // Players report again every few seconds; ListenBrainz hears of a song once.
    private readonly ConcurrentDictionary<string, string> _announced = new();
    private readonly ConcurrentDictionary<string, string> _toAnnounce = new();

    public void Wake() => _woken.Writer.TryWrite(true);

    public void Playing(string accountId, string songId)
    {
        if (_announced.TryGetValue(accountId, out var last) && last == songId)
        {
            return;
        }

        _announced[accountId] = songId;
        _toAnnounce[accountId] = songId;
        Wake();
    }

    /// <summary>A play of the song was kept, so starting it again is news again.</summary>
    public void Played(string accountId)
    {
        _announced.TryRemove(accountId, out _);
        Wake();
    }

    public string? TakePlaying(string accountId) => _toAnnounce.TryRemove(accountId, out var songId) ? songId : null;

    /// <summary>Waits to be woken; false once cancelled.</summary>
    public async Task<bool> WaitAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _woken.Reader.ReadAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }
}
