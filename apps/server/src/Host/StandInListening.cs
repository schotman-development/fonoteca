using Fonoteca.Listening.Accounts;
using Fonoteca.Listening.Hearts;
using Fonoteca.Listening.Plays;

namespace Fonoteca.Host;

/// <summary>Nothing hearted, rated or played, until the Listening module keeps any of it.</summary>
internal sealed class StandInListening : IHearts, IRatings, IPlayHistory
{
    private static readonly Task<IReadOnlyList<string>> Nothing = Task.FromResult<IReadOnlyList<string>>([]);

    public Task<IReadOnlyList<Heart>> GetHeartedAsync(Account account, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Heart>>([]);

    public Task<IReadOnlyList<string>> GetHighestRatedAsync(Account account, CancellationToken cancellationToken) =>
        Nothing;

    public Task<IReadOnlyList<string>> GetMostPlayedAlbumsAsync(Account account, CancellationToken cancellationToken) =>
        Nothing;

    public Task<IReadOnlyList<string>> GetRecentlyPlayedAlbumsAsync(
        Account account,
        CancellationToken cancellationToken) => Nothing;

    public Task<IReadOnlyList<PlayingNow>> GetPlayingNowAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<PlayingNow>>([]);
}
