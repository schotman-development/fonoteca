using Fonoteca.Listening.Storage;
using Microsoft.EntityFrameworkCore;

namespace Fonoteca.Listening.Accounts;

internal sealed class AvatarStore(IDbContextFactory<ListeningDbContext> database) : IAvatars
{
    public async Task<Avatar?> FindAsync(string username, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        if (await AccountStore.FindRowAsync(context, username, cancellationToken).ConfigureAwait(false) is not { } account)
        {
            return null;
        }

        var row = await context.Avatars.AsNoTracking()
            .FirstOrDefaultAsync(avatar => avatar.AccountId == account.Id, cancellationToken)
            .ConfigureAwait(false);
        return row is null ? null : new Avatar(row.Content, row.ContentType);
    }

    public async Task SetAsync(Account account, Avatar avatar, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var row = await context.Avatars.FirstOrDefaultAsync(each => each.AccountId == account.Id, cancellationToken)
            .ConfigureAwait(false);
        if (row is null)
        {
            context.Avatars.Add(new AvatarRow { AccountId = account.Id, Content = avatar.Content, ContentType = avatar.ContentType });
        }
        else
        {
            row.Content = avatar.Content;
            row.ContentType = avatar.ContentType;
        }

        await AccountGone.IgnoreAsync(() => context.SaveChangesAsync(cancellationToken)).ConfigureAwait(false);
    }

    public async Task RemoveAsync(Account account, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await context.Avatars.Where(row => row.AccountId == account.Id).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
    }
}
