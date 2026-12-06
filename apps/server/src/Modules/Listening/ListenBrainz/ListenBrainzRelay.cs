using Fonoteca.Listening.Accounts;
using Fonoteca.Listening.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Fonoteca.Listening.ListenBrainz;

/// <summary>
/// Sends each linked account's plays to its ListenBrainz, in the order they were kept, and the song its
/// player has just started. A send that fails waits for the next wake: nothing retries on a timer.
/// </summary>
internal sealed partial class ListenBrainzRelay(
    IDbContextFactory<ListeningDbContext> database,
    PasswordVault vault,
    ListenBrainzClient client,
    IListenedTracks tracks,
    ListenBrainzSignal signal,
    ILogger<ListenBrainzRelay> log) : IListenBrainzRelay
{
    /// <summary>ListenBrainz asks for no more than one request a second.</summary>
    private static readonly TimeSpan BetweenRequests = TimeSpan.FromSeconds(1);

    /// <summary>Sends once at start, for what was kept while the server was down, then whenever woken.</summary>
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        signal.Wake();
        while (await signal.WaitAsync(cancellationToken).ConfigureAwait(false))
        {
            await SendAllAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    public async Task SendAllAsync(CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var links = await context.ListenBrainzLinks.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false);
        foreach (var link in links)
        {
            try
            {
                var token = vault.Open(ListenBrainzLinkStore.PurposeOf(link.AccountId), link.Token);
                await SendPlaysAsync(link, token, cancellationToken).ConfigureAwait(false);
                await SendPlayingNowAsync(link.AccountId, token, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                // One account's trouble, or ListenBrainz's, must not stop the others or the host: the next wake tries again.
                Failed(log, exception.GetType().Name);
            }
        }
    }

    private async Task SendPlaysAsync(ListenBrainzLinkRow link, string token, CancellationToken cancellationToken)
    {
        var sentThrough = link.SentThroughPlayId;
        while (true)
        {
            using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
            var plays = await context.Plays
                .AsNoTracking()
                .Where(play => play.AccountId == link.AccountId && play.Id > sentThrough && !play.IsImported)
                .OrderBy(play => play.Id)
                .Take(ListenBrainzClient.PageSize)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            if (plays.Count == 0)
            {
                return;
            }

            var found = await tracks
                .FindTracksAsync(plays.Select(play => play.SongId).Distinct().ToList(), cancellationToken)
                .ConfigureAwait(false);

            // A song the library lost, or one with no artist to name, cannot be a listen: it is passed over.
            var listens = plays
                .Where(play => found.TryGetValue(play.SongId, out var track) && !string.IsNullOrEmpty(track.Artist))
                .Select(play => (play.At, found[play.SongId]))
                .ToList();
            if (listens.Count > 0)
            {
                try
                {
                    await client.SubmitListensAsync(token, listens, cancellationToken).ConfigureAwait(false);
                }
                catch (ListenBrainzException refused) when (refused.IsRefusal)
                {
                    // The same batch would be refused again, and every later play would wait behind it.
                    Refused(log, listens.Count);
                }
            }

            sentThrough = plays[^1].Id;
            await context.ListenBrainzLinks
                .Where(row => row.AccountId == link.AccountId)
                .ExecuteUpdateAsync(
                    set => set.SetProperty(row => row.SentThroughPlayId, sentThrough),
                    cancellationToken)
                .ConfigureAwait(false);
            if (plays.Count < ListenBrainzClient.PageSize)
            {
                return;
            }

            await Task.Delay(BetweenRequests, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task SendPlayingNowAsync(string accountId, string token, CancellationToken cancellationToken)
    {
        if (signal.TakePlaying(accountId) is not { } songId)
        {
            return;
        }

        var found = await tracks.FindTracksAsync([songId], cancellationToken).ConfigureAwait(false);
        if (found.TryGetValue(songId, out var track) && !string.IsNullOrEmpty(track.Artist))
        {
            await client.SubmitPlayingNowAsync(token, track, cancellationToken).ConfigureAwait(false);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Sending to ListenBrainz failed for an account: {Reason}")]
    private static partial void Failed(ILogger log, string reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "ListenBrainz refused {Count} plays and they are not sent.")]
    private static partial void Refused(ILogger log, int count);
}
