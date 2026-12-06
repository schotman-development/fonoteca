using Fonoteca.Listening.Storage;
using Microsoft.EntityFrameworkCore;

namespace Fonoteca.Listening.Albums;

/// <summary>Told by the host when the library finds an album under a new id.</summary>
public interface IAlbumRenames
{
    /// <summary>
    /// Moves everything kept about the album to its new id. Where an account already hearted or
    /// rated the new id, that one stays.
    /// </summary>
    Task RenameAsync(string oldId, string newId, CancellationToken cancellationToken);
}

internal sealed class AlbumRenames(IDbContextFactory<ListeningDbContext> database) : IAlbumRenames
{
    public async Task RenameAsync(string oldId, string newId, CancellationToken cancellationToken)
    {
        if (oldId == newId)
        {
            return;
        }

        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        using var transaction = await context.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            DELETE FROM listening.hearts old WHERE old."ItemId" = {oldId} AND EXISTS
                (SELECT 1 FROM listening.hearts new WHERE new."AccountId" = old."AccountId" AND new."ItemId" = {newId})
            """,
            cancellationToken).ConfigureAwait(false);
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""UPDATE listening.hearts SET "ItemId" = {newId} WHERE "ItemId" = {oldId}""",
            cancellationToken).ConfigureAwait(false);
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            DELETE FROM listening.ratings old WHERE old."ItemId" = {oldId} AND EXISTS
                (SELECT 1 FROM listening.ratings new WHERE new."AccountId" = old."AccountId" AND new."ItemId" = {newId})
            """,
            cancellationToken).ConfigureAwait(false);
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""UPDATE listening.ratings SET "ItemId" = {newId} WHERE "ItemId" = {oldId}""",
            cancellationToken).ConfigureAwait(false);
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""UPDATE listening.plays SET "AlbumId" = {newId} WHERE "AlbumId" = {oldId}""",
            cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }
}
