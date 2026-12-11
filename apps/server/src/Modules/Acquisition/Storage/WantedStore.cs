using Microsoft.EntityFrameworkCore;

namespace Fonoteca.Acquisition.Storage;

internal sealed class WantedStore(IDbContextFactory<AcquisitionDbContext> database)
{
    public async Task<IReadOnlyList<SearchRow>> FindSearchesAsync(IReadOnlyCollection<string> artistKeys, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        return await context.Searches
            .Where(row => artistKeys.Contains(row.ArtistKey))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task SaveAnswerAsync(string artistKey, string providerId, DateTimeOffset at, string resultsJson, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO acquisition.searches ("ArtistKey", "ProviderId", "Answered", "ResultsJson", "Problem")
            VALUES ({artistKey}, {providerId}, {at}, {resultsJson}, NULL)
            ON CONFLICT ("ArtistKey", "ProviderId")
            DO UPDATE SET "Answered" = {at}, "ResultsJson" = {resultsJson}, "Problem" = NULL
            """,
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Keeps what the provider answered before, so a provider that is down does not empty the list.</summary>
    public async Task SaveProblemAsync(string artistKey, string providerId, string problem, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO acquisition.searches ("ArtistKey", "ProviderId", "Answered", "ResultsJson", "Problem")
            VALUES ({artistKey}, {providerId}, NULL, '[]', {problem})
            ON CONFLICT ("ArtistKey", "ProviderId")
            DO UPDATE SET "Problem" = {problem}
            """,
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<DismissedRow>> ListDismissedAsync(string accountId, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        return await context.Dismissed
            .Where(row => row.AccountId == accountId)
            .OrderBy(row => row.ArtistKey)
            .ThenBy(row => row.TitleKey)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task DismissAsync(DismissedRow row, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO acquisition.dismissed ("AccountId", "ArtistKey", "TitleKey", "Artist", "Title", "At")
            VALUES ({row.AccountId}, {row.ArtistKey}, {row.TitleKey}, {row.Artist}, {row.Title}, {row.At})
            ON CONFLICT DO NOTHING
            """,
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<bool> RestoreAsync(string accountId, string artistKey, string titleKey, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        return await context.Dismissed
            .Where(row => row.AccountId == accountId && row.ArtistKey == artistKey && row.TitleKey == titleKey)
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false) == 1;
    }

    public async Task<IReadOnlyList<WantRow>> ListWantsAsync(string accountId, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        return await context.Wants
            .Where(row => row.AccountId == accountId)
            .OrderBy(row => row.ArtistKey)
            .ThenBy(row => row.TitleKey)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<int> CountWantsAsync(string accountId, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        return await context.Wants.CountAsync(row => row.AccountId == accountId, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>False where the account wanted it already; the first want of an album stands.</summary>
    public async Task<bool> AddWantAsync(WantRow row, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        return await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO acquisition.wants ("AccountId", "ArtistKey", "TitleKey", "Artist", "Title", "Year", "ReleaseGroupId", "At")
            VALUES ({row.AccountId}, {row.ArtistKey}, {row.TitleKey}, {row.Artist}, {row.Title}, {row.Year}, {row.ReleaseGroupId}, {row.At})
            ON CONFLICT DO NOTHING
            """,
            cancellationToken).ConfigureAwait(false) == 1;
    }

    public async Task<bool> RemoveWantAsync(string accountId, string artistKey, string titleKey, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        return await context.Wants
            .Where(row => row.AccountId == accountId && row.ArtistKey == artistKey && row.TitleKey == titleKey)
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false) == 1;
    }
}
