using Fonoteca.Listening.Accounts;
using Fonoteca.Listening.Hearts;
using Fonoteca.Listening.PlayQueues;
using Fonoteca.Listening.Plays;

namespace Fonoteca.OpenSubsonic.Tests;

/// <summary>
/// What the account listened to, at a time that stands still. Reads give what a test set up;
/// writes are only noted.
/// </summary>
internal sealed class SampleListening : TimeProvider, IHearts, IRatings, IPlayHistory, IPlayQueues
{
    public static readonly DateTimeOffset Now = new(2026, 3, 4, 12, 0, 0, TimeSpan.Zero);

    /// <summary>The hearted ids; each was hearted a day before the one ahead of it.</summary>
    public IReadOnlyList<string> Hearted { get; init; } = [];
    public IReadOnlyList<string> Rated { get; init; } = [];
    public IReadOnlyList<string> MostPlayed { get; init; } = [];
    public IReadOnlyList<string> RecentlyPlayed { get; init; } = [];
    public IReadOnlyList<PlayingNow> Playing { get; init; } = [];
    public Dictionary<string, int> Ratings { get; init; } = [];
    public Dictionary<string, PlayTally> Tallies { get; init; } = [];

    /// <summary>Every write asked for, in the order asked.</summary>
    public List<Write> Writes { get; } = [];

    /// <summary>How far a test has moved the clock on.</summary>
    public TimeSpan Elapsed { get; set; }

    public override DateTimeOffset GetUtcNow() => Now + Elapsed;

    public async Task<IReadOnlyList<Heart>> GetHeartedAsync(Account account, CancellationToken cancellationToken) =>
        (await Of(account, Hearted)).Select((id, place) => new Heart(id, Now.AddDays(-place))).ToList();

    public Task AddAsync(Account account, IReadOnlyList<string> ids, CancellationToken cancellationToken) =>
        Note(new Write("heart", account.Username, string.Join(' ', ids)));

    public Task RemoveAsync(Account account, IReadOnlyList<string> ids, CancellationToken cancellationToken) =>
        Note(new Write("unheart", account.Username, string.Join(' ', ids)));

    public Task<IReadOnlyList<string>> GetHighestRatedAsync(Account account, CancellationToken cancellationToken) =>
        Of(account, Rated);

    public Task<IReadOnlyDictionary<string, int>> GetRatingsAsync(Account account, CancellationToken stop) =>
        Task.FromResult<IReadOnlyDictionary<string, int>>(IsListener(account) ? Ratings : []);

    public Task SetAsync(Account account, IReadOnlyList<string> ids, int rating, CancellationToken stop) =>
        Note(new Write($"rate {rating}", account.Username, string.Join(' ', ids)));

    public Task<IReadOnlyList<string>> GetMostPlayedAlbumsAsync(Account account, CancellationToken stop) =>
        Of(account, MostPlayed);

    public Task<IReadOnlyList<string>> GetRecentlyPlayedAlbumsAsync(Account account, CancellationToken stop) =>
        Of(account, RecentlyPlayed);

    public Task<IReadOnlyDictionary<string, PlayTally>> GetTalliesAsync(Account account, CancellationToken stop) =>
        Task.FromResult<IReadOnlyDictionary<string, PlayTally>>(IsListener(account) ? Tallies : []);

    /// <summary>The plays recorded, in the order asked.</summary>
    public List<Play> Recorded { get; } = [];

    public Task RecordAsync(Account account, IReadOnlyList<Play> plays, CancellationToken cancellationToken)
    {
        Recorded.AddRange(plays);
        return Note(new Write("play", account.Username, string.Join(' ', plays.Select(play => play.SongId))));
    }

    public Task StartPlayingAsync(
        Account account,
        string songId,
        TimeSpan? songLength,
        string playerName,
        CancellationToken cancellationToken) =>
        Note(new Write($"playing on {playerName} for {songLength}", account.Username, songId));

    /// <summary>The playback reports taken in, in the order asked.</summary>
    public List<PlaybackReport> Reports { get; } = [];

    public Task ReportPlaybackAsync(Account account, PlaybackReport report, CancellationToken cancellationToken)
    {
        Reports.Add(report);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<PlayingNow>> GetPlayingNowAsync(CancellationToken cancellationToken) =>
        Task.FromResult(Playing);

    private readonly Dictionary<string, PlayQueueSave> _queues = [];

    Task<PlayQueueSave?> IPlayQueues.FindAsync(Account account, CancellationToken cancellationToken) =>
        Task.FromResult(_queues.GetValueOrDefault(account.Username));

    public Task SaveAsync(Account account, PlayQueueState queue, string changedBy, CancellationToken stop)
    {
        _queues[account.Username] = new PlayQueueSave(queue, changedBy, GetUtcNow());
        return Task.CompletedTask;
    }

    private static bool IsListener(Account account) => account.Username == SurfaceUnderTest.Username;

    private static Task<IReadOnlyList<string>> Of(Account account, IReadOnlyList<string> ids) =>
        Task.FromResult(IsListener(account) ? ids : []);

    private Task Note(Write write)
    {
        Writes.Add(write);
        return Task.CompletedTask;
    }

    public sealed record Write(string What, string Username, string Ids);
}
