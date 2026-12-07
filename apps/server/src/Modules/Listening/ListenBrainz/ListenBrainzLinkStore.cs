using Fonoteca.Listening.Accounts;
using Fonoteca.Listening.Storage;
using Microsoft.EntityFrameworkCore;

namespace Fonoteca.Listening.ListenBrainz;

internal sealed class ListenBrainzLinkStore(
    IDbContextFactory<ListeningDbContext> database,
    PasswordVault vault,
    ListenBrainzClient client,
    ListenBrainzSignal signal) : IListenBrainzLinks
{
    public async Task<ListenBrainzLink?> FindAsync(Account account, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var user = await context.ListenBrainzLinks
            .Where(link => link.AccountId == account.Id)
            .Select(link => link.ListenBrainzUser)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
        return user is null ? null : new ListenBrainzLink(user);
    }

    public async Task<ListenBrainzLink?> LinkAsync(Account account, string token, CancellationToken cancellationToken)
    {
        if (await client.ValidateTokenAsync(token, cancellationToken).ConfigureAwait(false) is not { } user)
        {
            return null;
        }

        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var sealedToken = vault.Seal(PurposeOf(account.Id), token);
        // What was played before linking is not sent: only what is played from now on.
        await context.Plays
            .Where(play => play.AccountId == account.Id && play.IsWaitingToBeSent)
            .ExecuteUpdateAsync(set => set.SetProperty(play => play.IsWaitingToBeSent, false), cancellationToken)
            .ConfigureAwait(false);
        var link = await context.ListenBrainzLinks.FindAsync([account.Id], cancellationToken).ConfigureAwait(false);
        if (link is null)
        {
            context.ListenBrainzLinks.Add(new ListenBrainzLinkRow
            {
                AccountId = account.Id,
                ListenBrainzUser = user,
                Token = sealedToken,
            });
        }
        else
        {
            link.ListenBrainzUser = user;
            link.Token = sealedToken;
        }

        await AccountGone.IgnoreAsync(() => context.SaveChangesAsync(cancellationToken)).ConfigureAwait(false);
        signal.Wake();
        return new ListenBrainzLink(user);
    }

    public async Task UnlinkAsync(Account account, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await context.ListenBrainzLinks
            .Where(link => link.AccountId == account.Id)
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>What a token is sealed for, so it does not open as the same account's password.</summary>
    public static string PurposeOf(string accountId) => accountId + "/listenbrainz";
}
