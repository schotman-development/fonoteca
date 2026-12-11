using Fonoteca.Acquisition.Storage;

namespace Fonoteca.Acquisition.Wanted;

/// <summary>What a person asks to be wanted: an album by artist and title, and the release group where known.</summary>
public sealed record NewWant(string? Artist, string? Title, int? Year, string? ReleaseGroupId);

public enum WantOutcome
{
    Added,
    AlreadyWanted,

    /// <summary>An unusable name, a year out of range, or a release group that is not a MusicBrainz id.</summary>
    Invalid,

    TooMany,
}

/// <summary>The albums an account asked for by name, kept beside the artists it follows.</summary>
internal sealed class Wants(WantedStore store, TimeProvider time)
{
    /// <summary>Each wanted artist costs a search at every provider a day, as a follow does, so an account's list is bounded.</summary>
    public const int MaximumPerAccount = 500;

    private const int FirstYear = 1000;
    private const int LastYear = 9999;

    public Task<IReadOnlyList<WantRow>> ListAsync(string accountId, CancellationToken cancellationToken) =>
        store.ListWantsAsync(accountId, cancellationToken);

    public async Task<WantOutcome> AddAsync(string accountId, NewWant want, CancellationToken cancellationToken)
    {
        if (!Names.IsUsable(want.Artist)
            || !Names.IsUsable(want.Title)
            || want.Year is < FirstYear or > LastYear
            || (want.ReleaseGroupId is not null && !Guid.TryParse(want.ReleaseGroupId, out _)))
        {
            return WantOutcome.Invalid;
        }

        if (await store.CountWantsAsync(accountId, cancellationToken).ConfigureAwait(false) >= MaximumPerAccount)
        {
            return WantOutcome.TooMany;
        }

        var added = await store.AddWantAsync(
            new WantRow
            {
                AccountId = accountId,
                ArtistKey = Names.Fold(want.Artist!),
                TitleKey = Names.Fold(want.Title!),
                Artist = want.Artist!.Trim(),
                Title = want.Title!.Trim(),
                Year = want.Year,
                ReleaseGroupId = want.ReleaseGroupId is null ? null : Guid.Parse(want.ReleaseGroupId).ToString(),
                At = time.GetUtcNow(),
            },
            cancellationToken).ConfigureAwait(false);
        return added ? WantOutcome.Added : WantOutcome.AlreadyWanted;
    }

    public Task<bool> RemoveAsync(string accountId, string artist, string title, CancellationToken cancellationToken) =>
        store.RemoveWantAsync(accountId, Names.Fold(artist), Names.Fold(title), cancellationToken);
}
