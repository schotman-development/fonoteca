using System.Text.Json;
using Fonoteca.Insights.Sources;
using Fonoteca.Insights.Storage;
using Fonoteca.Sdk.MusicBrainz;
using Microsoft.EntityFrameworkCore;

namespace Fonoteca.Insights;

/// <summary>
/// MusicBrainz's answers, asked once. The ask is stamped whatever the answer, so what MusicBrainz has
/// never heard of is not asked at every call; "no such thing" is asked again after
/// <see cref="InsightsOptions.NothingFoundRetryAfter"/>, an answer that found something never. A call that
/// could not be answered stores nothing and throws, so asking again is what answers it.
/// </summary>
internal sealed class MusicBrainzStore(
    IDbContextFactory<InsightsDbContext> database,
    MusicBrainzCatalogue catalogue,
    InsightsOptions options,
    TimeProvider clock) : IMusicBrainz, IDisposable
{
    // One ask at a time: the gate lets one call through a second anyway, and two callers wanting the
    // same id would otherwise both fetch it and collide on its row.
    private readonly SemaphoreSlim _oneAsk = new(1);

    public void Dispose() => _oneAsk.Dispose();

    public Task<MusicBrainzArtist?> FindArtistAsync(Guid artistId, CancellationToken cancellationToken) =>
        FindAsync(MusicBrainzKind.Artist, artistId, catalogue.GetArtistAsync, cancellationToken);

    public async Task<KeptArtist?> FindKeptArtistAsync(Guid artistId, CancellationToken cancellationToken) =>
        await ReadAsync(MusicBrainzKind.Artist, artistId.ToString(), cancellationToken).ConfigureAwait(false) is { } row
            ? new KeptArtist(Read<MusicBrainzArtist>(row), row.AskedAt)
            : null;

    public async Task<MusicBrainzArtist?> AskArtistAgainAsync(Guid artistId, CancellationToken cancellationToken)
    {
        try
        {
            return await FindAsync(MusicBrainzKind.Artist, artistId, catalogue.GetArtistAsync, cancellationToken, askAgain: true)
                .ConfigureAwait(false);
        }
        catch (MusicBrainzUnavailableException)
        {
            // What is kept stands until MusicBrainz answers; with nothing kept there is nothing to stand on.
            if (await FindKeptArtistAsync(artistId, cancellationToken).ConfigureAwait(false) is not { } kept)
            {
                throw;
            }

            return kept.Artist;
        }
    }

    public Task<MusicBrainzRelease?> FindReleaseAsync(Guid releaseId, CancellationToken cancellationToken) =>
        FindAsync(MusicBrainzKind.Release, releaseId, catalogue.GetReleaseAsync, cancellationToken);

    public Task<MusicBrainzWork?> FindWorkAsync(Guid workId, CancellationToken cancellationToken) =>
        FindAsync(MusicBrainzKind.Work, workId, catalogue.GetWorkAsync, cancellationToken);

    public Task<IReadOnlyList<MusicBrainzReleaseHit>> SearchReleasesAsync(string query, CancellationToken cancellationToken) =>
        string.IsNullOrWhiteSpace(query)
            ? Task.FromResult<IReadOnlyList<MusicBrainzReleaseHit>>([])
            : catalogue.SearchReleasesAsync(query, cancellationToken);

    private async Task<T?> FindAsync<T>(
        MusicBrainzKind kind,
        Guid id,
        Func<Guid, CancellationToken, Task<T?>> ask,
        CancellationToken cancellationToken,
        bool askAgain = false)
        where T : class
    {
        var key = id.ToString();
        var row = await ReadAsync(kind, key, cancellationToken).ConfigureAwait(false);
        if (row is not null && !askAgain && !NeedsAsking(row))
        {
            return Read<T>(row);
        }

        await _oneAsk.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // Another caller may have asked while this one waited.
            row = await ReadAsync(kind, key, cancellationToken).ConfigureAwait(false);
            if (row is not null && !askAgain && !NeedsAsking(row))
            {
                return Read<T>(row);
            }

            var answer = await ask(id, cancellationToken).ConfigureAwait(false);
            await KeepAsync(kind, key, answer is null ? null : JsonSerializer.Serialize(answer), cancellationToken)
                .ConfigureAwait(false);
            return answer;
        }
        finally
        {
            _oneAsk.Release();
        }
    }

    private bool NeedsAsking(MusicBrainzAnswerRow row) =>
        row.Document is null && clock.GetUtcNow() - row.AskedAt > options.NothingFoundRetryAfter;

    private static T? Read<T>(MusicBrainzAnswerRow row)
        where T : class =>
        row.Document is null ? null : JsonSerializer.Deserialize<T>(row.Document);

    private async Task<MusicBrainzAnswerRow?> ReadAsync(MusicBrainzKind kind, string key, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        return await context.MusicBrainzAnswers.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Kind == kind && row.Id == key, cancellationToken)
            .ConfigureAwait(false);
    }

    private async Task KeepAsync(MusicBrainzKind kind, string key, string? document, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var row = await context.MusicBrainzAnswers
            .SingleOrDefaultAsync(row => row.Kind == kind && row.Id == key, cancellationToken)
            .ConfigureAwait(false);
        var now = clock.GetUtcNow();
        if (row is null)
        {
            context.MusicBrainzAnswers.Add(new MusicBrainzAnswerRow { Kind = kind, Id = key, Document = document, AskedAt = now });
        }
        else
        {
            (row.Document, row.AskedAt) = (document, now);
        }

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
