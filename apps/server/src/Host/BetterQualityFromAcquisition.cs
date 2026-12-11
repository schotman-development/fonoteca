using Fonoteca.Acquisition.Wanted;
using Fonoteca.Library.Playlists;

namespace Fonoteca.Host;

/// <summary>
/// What providers sell of the albums a playlist's songs are on, as Acquisition's wanted list tells it:
/// modules do not reference each other, so this is where the playlist screen meets the shop. The
/// provider's offer is a claim, and the best of an album's offers is told.
/// </summary>
internal sealed class BetterQualityFromAcquisition(IWanted wanted) : IBetterQualityOffers
{
    public async Task<IReadOnlyList<BetterQualityOffer>> FindAsync(
        string accountId,
        IReadOnlyCollection<string> heldAlbumIds,
        CancellationToken cancellationToken) =>
        [.. (await wanted.GetAsync(accountId, cancellationToken).ConfigureAwait(false)).Albums
            .Where(album => album is { Reason: WantedReason.Upgrade, Upgrade: not null } && heldAlbumIds.Contains(album.Upgrade.HeldAlbumId))
            .Select(album => (album.Upgrade!, Best: album.Offers.OrderByDescending(offer => offer.Quality.Lossless)
                .ThenByDescending(offer => offer.Quality.BitDepth ?? 0)
                .ThenByDescending(offer => offer.Quality.SampleRateHz ?? 0)
                .FirstOrDefault()))
            .Where(each => each.Best is not null)
            .Select(each => new BetterQualityOffer(each.Item1.HeldAlbumId, each.Best!.ProviderId, each.Best.AlbumId, each.Best.Format ?? each.Item1.OfferedFormat))];
}
