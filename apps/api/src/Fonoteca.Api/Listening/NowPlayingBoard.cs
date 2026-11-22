using System.Collections.Concurrent;
using Fonoteca.Domain.Catalogue;

namespace Fonoteca.Api.Listening;

/// <summary>What each account's client last said it is playing: <c>getNowPlaying</c>'s only source.</summary>
/// <remarks>
/// Memory only, by design: what is playing now is true for minutes and a
/// restart empties it, which a client's next <c>scrobble</c> refills. One
/// entry per account, so it cannot grow past the number of accounts; an entry
/// a client never ended (it died, it lost the network) is not removed here but
/// ignored by the reader once the song's own length has passed.
/// </remarks>
public sealed class NowPlayingBoard
{
    private readonly ConcurrentDictionary<Guid, NowPlaying> _byAccount = new();

    public void Set(Guid account, MediaFileId file, string playerName, DateTimeOffset startedUtc) =>
        _byAccount[account] = new NowPlaying(file, playerName, startedUtc);

    /// <summary>Ends the account's entry, but only if it is still that song: a client that has moved on has already replaced it.</summary>
    public void Finished(Guid account, MediaFileId file)
    {
        if (_byAccount.TryGetValue(account, out var current) && current.File == file)
        {
            _byAccount.TryRemove(new KeyValuePair<Guid, NowPlaying>(account, current));
        }
    }

    public IReadOnlyDictionary<Guid, NowPlaying> All() => new Dictionary<Guid, NowPlaying>(_byAccount);
}

public sealed record NowPlaying(MediaFileId File, string PlayerName, DateTimeOffset StartedUtc);
