using Microsoft.EntityFrameworkCore;

namespace Fonoteca.Acquisition.Storage;

/// <summary>What each provider offered as each held album: shared by every account, like the searches.</summary>
internal sealed class UpgradeStore(IDbContextFactory<AcquisitionDbContext> database)
{
    public async Task<IReadOnlyList<UpgradeMatchRow>> ListAsync(CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        return await context.UpgradeMatches.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task SaveAnswerAsync(string albumId, string providerId, DateTimeOffset at, string? offerJson, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO acquisition.upgrade_matches ("AlbumId", "ProviderId", "Attempted", "Answered", "OfferJson", "Problem")
            VALUES ({albumId}, {providerId}, {at}, {at}, {offerJson}, NULL)
            ON CONFLICT ("AlbumId", "ProviderId")
            DO UPDATE SET "Attempted" = {at}, "Answered" = {at}, "OfferJson" = {offerJson}, "Problem" = NULL
            """,
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Keeps what the provider answered before, so a provider that is down does not empty the list.</summary>
    public async Task SaveProblemAsync(string albumId, string providerId, DateTimeOffset at, string problem, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO acquisition.upgrade_matches ("AlbumId", "ProviderId", "Attempted", "Answered", "OfferJson", "Problem")
            VALUES ({albumId}, {providerId}, {at}, NULL, NULL, {problem})
            ON CONFLICT ("AlbumId", "ProviderId")
            DO UPDATE SET "Attempted" = {at}, "Problem" = {problem}
            """,
            cancellationToken).ConfigureAwait(false);
    }
}
