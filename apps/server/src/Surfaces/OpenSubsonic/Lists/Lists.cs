using System.Diagnostics.CodeAnalysis;
using Fonoteca.OpenSubsonic.Browsing;
using Fonoteca.OpenSubsonic.Media;

namespace Fonoteca.OpenSubsonic.Lists;

public sealed record AlbumList
{
    public IReadOnlyList<Child>? Album { get; init; }
}

public sealed record AlbumList2
{
    public IReadOnlyList<AlbumID3>? Album { get; init; }
}

public sealed record Starred
{
    public IReadOnlyList<Artist>? Artist { get; init; }
    public IReadOnlyList<Child>? Album { get; init; }
    public IReadOnlyList<Child>? Song { get; init; }
}

public sealed record Starred2
{
    public IReadOnlyList<ArtistID3>? Artist { get; init; }
    public IReadOnlyList<AlbumID3>? Album { get; init; }
    public IReadOnlyList<Child>? Song { get; init; }
}

public sealed record NowPlayingEntry : Child
{
    public NowPlayingEntry()
    {
    }

    [SetsRequiredMembers]
    public NowPlayingEntry(Child song, string username, int minutesAgo, int playerId)
        : base(song)
    {
        Username = username;
        MinutesAgo = minutesAgo;
        PlayerId = playerId;
    }

    public required string Username { get; init; }
    public required int MinutesAgo { get; init; }
    public required int PlayerId { get; init; }
    public string? PlayerName { get; init; }
    public string? State { get; init; }
    public long? PositionMs { get; init; }
    public double? PlaybackRate { get; init; }
}

public sealed record NowPlaying
{
    public required IReadOnlyList<NowPlayingEntry> Entry { get; init; }
}
