using Fonoteca.Listening.Accounts;
using Fonoteca.Listening.Hearts;
using Fonoteca.Listening.Plays;

namespace Fonoteca.OpenSubsonic.Tests;

/// <summary>What the account listened to, at a time that stands still.</summary>
internal sealed class SampleListening : TimeProvider, IHearts, IRatings, IPlayHistory
{
    public static readonly DateTimeOffset Now = new(2026, 3, 4, 12, 0, 0, TimeSpan.Zero);

    /// <summary>The hearted ids; each was hearted a day before the one ahead of it.</summary>
    public IReadOnlyList<string> Hearted { get; init; } = [];
    public IReadOnlyList<string> Rated { get; init; } = [];
    public IReadOnlyList<string> MostPlayed { get; init; } = [];
    public IReadOnlyList<string> RecentlyPlayed { get; init; } = [];
    public IReadOnlyList<PlayingNow> Playing { get; init; } = [];

    public override DateTimeOffset GetUtcNow() => Now;

    public async Task<IReadOnlyList<Heart>> GetHeartedAsync(Account account, CancellationToken cancellationToken) =>
        (await Of(account, Hearted)).Select((id, place) => new Heart(id, Now.AddDays(-place))).ToList();

    public Task<IReadOnlyList<string>> GetHighestRatedAsync(Account account, CancellationToken cancellationToken) =>
        Of(account, Rated);

    public Task<IReadOnlyList<string>> GetMostPlayedAlbumsAsync(Account account, CancellationToken stop) =>
        Of(account, MostPlayed);

    public Task<IReadOnlyList<string>> GetRecentlyPlayedAlbumsAsync(Account account, CancellationToken stop) =>
        Of(account, RecentlyPlayed);

    public Task<IReadOnlyList<PlayingNow>> GetPlayingNowAsync(CancellationToken cancellationToken) =>
        Task.FromResult(Playing);

    private static Task<IReadOnlyList<string>> Of(Account account, IReadOnlyList<string> ids) =>
        Task.FromResult<IReadOnlyList<string>>(account.Username == SurfaceUnderTest.Username ? ids : []);
}
