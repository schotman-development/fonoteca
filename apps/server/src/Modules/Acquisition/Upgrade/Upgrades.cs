using System.Text.Json;
using Fonoteca.Acquisition.Download;
using Fonoteca.Acquisition.Storage;
using Fonoteca.Sdk.Downloads;

namespace Fonoteca.Acquisition.Upgrade;

/// <summary>What a provider sells of a held album.</summary>
internal sealed record ProviderOffer(string ProviderId, OfferedAlbumSummary Album);

/// <summary>A held album and the offers that are better than it.</summary>
internal sealed record UpgradeOffers(HeldAlbum Held, IReadOnlyList<ProviderOffer> Offers);

/// <summary>
/// Finds, for the albums the library holds below hi-res, what providers sell of them. A provider is
/// asked about each album by its artist and title, a few albums at each refresh, and the answer is kept
/// (nothing found included) for a week and is the same for every account. Whether an offer is better is
/// decided at each read against what the library holds then.
/// </summary>
internal sealed class Upgrades(Providers providers, IHeldQuality held, UpgradeStore store, TimeProvider time)
{
    public static readonly TimeSpan AnswersKeptFor = TimeSpan.FromDays(7);

    /// <summary>Each album costs a search at every provider, so one refresh asks about this many at most.</summary>
    public const int AlbumsPerRefresh = 25;

    private const int SearchResults = 25;
    private const int MaximumQueryLength = 200;

    public async Task RefreshAsync(CancellationToken cancellationToken)
    {
        if (providers.Ids.Count == 0)
        {
            return;
        }

        var now = time.GetUtcNow();
        var known = (await store.ListAsync(cancellationToken).ConfigureAwait(false))
            .ToLookup(row => row.AlbumId)
            .ToDictionary(group => group.Key, group => group.ToDictionary(row => row.ProviderId));
        var due = (await held.GetAlbumIdsBelowHiResAsync(cancellationToken).ConfigureAwait(false))
            .Select(id => (Id: id, Rows: known.GetValueOrDefault(id) ?? []))
            .Where(album => providers.Ids.Any(provider => IsDue(album.Rows.GetValueOrDefault(provider), now)))
            .OrderBy(album => providers.Ids.Min(provider => album.Rows.GetValueOrDefault(provider)?.Attempted ?? DateTimeOffset.MinValue))
            .ThenBy(album => album.Id, StringComparer.Ordinal)
            .Take(AlbumsPerRefresh)
            .ToList();

        foreach (var album in await held.FindAsync([.. due.Select(album => album.Id)], cancellationToken).ConfigureAwait(false))
        {
            var rows = due.First(candidate => candidate.Id == album.AlbumId).Rows;
            foreach (var providerId in providers.Ids.Where(provider => IsDue(rows.GetValueOrDefault(provider), now)))
            {
                await AskAsync(album, providerId, now, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    /// <summary>The held albums a provider sells better than they are, as the library holds them now.</summary>
    public async Task<IReadOnlyList<UpgradeOffers>> GetAsync(CancellationToken cancellationToken)
    {
        var matches = (await store.ListAsync(cancellationToken).ConfigureAwait(false))
            .Where(row => row.OfferJson is not null && providers.Find(row.ProviderId) is not null)
            .ToList();
        var albums = await held.FindAsync([.. matches.Select(row => row.AlbumId).Distinct()], cancellationToken).ConfigureAwait(false);

        var upgrades = new List<UpgradeOffers>();
        foreach (var album in albums)
        {
            var offers = matches
                .Where(row => row.AlbumId == album.AlbumId)
                .Select(row => new ProviderOffer(row.ProviderId, JsonSerializer.Deserialize<OfferedAlbumSummary>(row.OfferJson!, ProviderJson.Options)!))
                .Where(offer => UpgradeRule.IsSameAlbum(album.Artist, album.Title, offer.Album.Artist, offer.Album.Title)
                    && UpgradeRule.IsUpgrade(album, offer.Album.Quality, offer.Album.TrackCount))
                .ToList();
            if (offers.Count > 0)
            {
                upgrades.Add(new UpgradeOffers(album, offers));
            }
        }

        return upgrades;
    }

    private static bool IsDue(UpgradeMatchRow? row, DateTimeOffset now) =>
        row?.Answered is not { } answered || now - answered >= AnswersKeptFor;

    private async Task AskAsync(HeldAlbum album, string providerId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (album.Artist is null)
        {
            // Nobody can be named as the album's artist, so no offer can be shown to be the album.
            await store.SaveAnswerAsync(album.AlbumId, providerId, now, null, cancellationToken).ConfigureAwait(false);
            return;
        }

        try
        {
            var query = $"{album.Artist} {album.Title}";
            var results = await providers.Find(providerId)!
                .SearchAsync(query.Length > MaximumQueryLength ? query[..MaximumQueryLength] : query, SearchResults, cancellationToken)
                .ConfigureAwait(false);
            var offer = UpgradeRule.BestMatch(album, results);
            await store.SaveAnswerAsync(
                album.AlbumId,
                providerId,
                now,
                offer is null ? null : JsonSerializer.Serialize(offer, ProviderJson.Options),
                cancellationToken).ConfigureAwait(false);
        }
        catch (ProviderException failed)
        {
            await store.SaveProblemAsync(album.AlbumId, providerId, now, ProviderText.Clean(failed.Message), cancellationToken).ConfigureAwait(false);
        }
    }
}
