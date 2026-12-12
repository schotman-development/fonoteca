using System.Text.Json;
using Fonoteca.Acquisition.Download;
using Fonoteca.Acquisition.Follow;
using Fonoteca.Acquisition.Storage;
using Fonoteca.Acquisition.Upgrade;
using Fonoteca.Sdk.Audio;
using Fonoteca.Sdk.Downloads;

namespace Fonoteca.Acquisition.Wanted;

internal sealed class Wanted(
    Providers providers,
    IFollows follows,
    WantedStore store,
    Wants wants,
    Upgrades upgrades,
    IHeldQuality heldQuality,
    IHeldAlbums held,
    TimeProvider time) : IWanted
{
    /// <summary>A provider is not asked about an artist again within this.</summary>
    public static readonly TimeSpan AnswersKeptFor = TimeSpan.FromDays(1);

    // A provider answers the best matches; an artist with more albums than this shows the first of them.
    private const int SearchResults = 25;

    public async Task<WantedList> GetAsync(string accountId, CancellationToken cancellationToken)
    {
        var followed = await follows.GetAsync(accountId, cancellationToken).ConfigureAwait(false);
        var requested = await wants.ListAsync(accountId, cancellationToken).ConfigureAwait(false);
        var searches = await store.FindSearchesAsync(ArtistKeys(followed, requested), cancellationToken).ConfigureAwait(false);
        var dismissed = await store.ListDismissedAsync(accountId, cancellationToken).ConfigureAwait(false);
        var dismissedKeys = dismissed.Select(row => (row.ArtistKey, row.TitleKey)).ToHashSet();
        var requestedKeys = requested.Select(row => (row.ArtistKey, row.TitleKey)).ToHashSet();

        var albums = new List<WantedAlbum>();
        var problems = new List<WantedProblem>();
        foreach (var follow in followed)
        {
            var key = Names.Fold(follow.Name);
            var answers = searches.Where(search => search.ArtistKey == key).ToList();
            problems.AddRange(answers
                .Where(search => search.Problem is not null)
                .Select(search => new WantedProblem(follow.Name, search.ProviderId, search.Problem!)));
            albums.AddRange(await MissingAsync(follow.Name, key, answers, dismissedKeys.Concat(requestedKeys).ToHashSet(), cancellationToken).ConfigureAwait(false));
        }

        foreach (var want in requested.Where(want => !dismissedKeys.Contains((want.ArtistKey, want.TitleKey))))
        {
            var answers = searches.Where(search => search.ArtistKey == want.ArtistKey).ToList();
            problems.AddRange(answers
                .Where(search => search.Problem is not null && !followed.Any(follow => Names.Fold(follow.Name) == want.ArtistKey))
                .Select(search => new WantedProblem(want.Artist, search.ProviderId, search.Problem!)));
            if (await RequestedAsync(want, answers, cancellationToken).ConfigureAwait(false) is { } album)
            {
                albums.Add(album);
            }
        }

        albums.AddRange((await upgrades.GetAsync(cancellationToken).ConfigureAwait(false))
            .Where(upgrade => !dismissedKeys.Contains((Names.Fold(upgrade.Held.Artist!), Names.Fold(upgrade.Held.Title))))
            .Select(UpgradeRow));

        return new WantedList(
            [.. (await WithDownloadStateAsync(albums, cancellationToken).ConfigureAwait(false))
                .OrderBy(album => album.Artist, StringComparer.CurrentCultureIgnoreCase)
                .ThenByDescending(album => album.Year)
                .ThenBy(album => album.Title, StringComparer.CurrentCultureIgnoreCase)],
            [.. dismissed.Select(row => new DismissedAlbum(row.Artist, row.Title, row.At))],
            problems,
            searches.Count == 0 ? null : searches.Min(search => search.Answered));
    }

    public async Task RefreshAsync(string accountId, CancellationToken cancellationToken)
    {
        var followed = await follows.GetAsync(accountId, cancellationToken).ConfigureAwait(false);
        var requested = await wants.ListAsync(accountId, cancellationToken).ConfigureAwait(false);
        var artists = followed.Select(follow => follow.Name)
            .Concat(requested.Select(want => want.Artist))
            .GroupBy(Names.Fold)
            .Select(group => group.First())
            .ToList();
        var known = await store.FindSearchesAsync(ArtistKeys(followed, requested), cancellationToken).ConfigureAwait(false);
        var now = time.GetUtcNow();
        foreach (var artist in artists)
        {
            var key = Names.Fold(artist);
            foreach (var providerId in providers.Ids)
            {
                var earlier = known.FirstOrDefault(search => search.ArtistKey == key && search.ProviderId == providerId);
                if (earlier?.Answered is { } answered && now - answered < AnswersKeptFor)
                {
                    continue;
                }

                await AskAsync(artist, key, providerId, now, cancellationToken).ConfigureAwait(false);
            }
        }

        await upgrades.RefreshAsync(cancellationToken).ConfigureAwait(false);
    }

    public Task<WantOutcome> WantAsync(string accountId, NewWant want, CancellationToken cancellationToken) =>
        wants.AddAsync(accountId, want, cancellationToken);

    public Task<bool> UnwantAsync(string accountId, string artist, string title, CancellationToken cancellationToken) =>
        wants.RemoveAsync(accountId, artist, title, cancellationToken);

    public async Task<bool> DismissAsync(string accountId, string artist, string title, CancellationToken cancellationToken)
    {
        if (!Names.IsUsable(artist) || !Names.IsUsable(title))
        {
            return false;
        }

        await store.DismissAsync(
            new DismissedRow
            {
                AccountId = accountId,
                ArtistKey = Names.Fold(artist),
                TitleKey = Names.Fold(title),
                Artist = artist.Trim(),
                Title = title.Trim(),
                At = time.GetUtcNow(),
            },
            cancellationToken).ConfigureAwait(false);
        return true;
    }

    public Task<bool> RestoreAsync(string accountId, string artist, string title, CancellationToken cancellationToken) =>
        store.RestoreAsync(accountId, Names.Fold(artist), Names.Fold(title), cancellationToken);

    private async Task AskAsync(string artist, string key, string providerId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        // A plugin provider can be switched off between listing the ids and asking; it is asked again once it is back.
        if (providers.Find(providerId) is not { } provider)
        {
            return;
        }

        try
        {
            var offered = await provider.SearchAsync(artist, SearchResults, cancellationToken).ConfigureAwait(false);
            var json = JsonSerializer.Serialize(offered.Take(SearchResults), ProviderJson.Options);
            await store.SaveAnswerAsync(key, providerId, now, json, cancellationToken).ConfigureAwait(false);
        }
        catch (ProviderException failed)
        {
            await store.SaveProblemAsync(key, providerId, ProviderText.Clean(failed.Message), cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<IEnumerable<WantedAlbum>> MissingAsync(
        string artist,
        string artistKey,
        List<SearchRow> answers,
        HashSet<(string ArtistKey, string TitleKey)> leftOut,
        CancellationToken cancellationToken)
    {
        var offers = OffersOf(artistKey, answers)
            .GroupBy(offer => Names.Fold(offer.Album.Title))
            .Where(group => !leftOut.Contains((artistKey, group.Key)));

        var missing = new List<WantedAlbum>();
        foreach (var group in offers)
        {
            var first = group.First().Album;
            if ((await held.FindAsync(artist, first.Title, cancellationToken).ConfigureAwait(false)).Count > 0)
            {
                continue;
            }

            missing.Add(new WantedAlbum(
                artist,
                ProviderText.Clean(first.Title),
                group.Select(offer => offer.Album.Year).FirstOrDefault(year => year is not null),
                [.. group.Select(Offer)]));
        }

        return missing;
    }

    public async Task<WantedOfferDetail?> FindOfferAsync(string providerId, string albumId, string? heldAlbumId, CancellationToken cancellationToken)
    {
        if (providers.Find(providerId) is not { } provider || !ProviderIds.IsValid(albumId))
        {
            return null;
        }

        if (await provider.FindAlbumAsync(albumId, cancellationToken).ConfigureAwait(false) is not { } album)
        {
            return null;
        }

        var heldSongs = heldAlbumId is null ? [] : await heldQuality.GetSongsAsync(heldAlbumId, cancellationToken).ConfigureAwait(false);
        var info = await InfoOrNullAsync(provider, cancellationToken).ConfigureAwait(false);
        return new WantedOfferDetail(
            providerId,
            album.Id,
            ProviderText.Clean(album.Title),
            album.Artist is null ? null : ProviderText.Clean(album.Artist),
            YearOf(album.ReleaseDate),
            album.CoverUrl,
            AudioFormatText.Of(album.Quality),
            info?.CanDownload ?? false,
            info is null ? "The provider could not be reached" : info.Problem,
            HeldTracks.Mark(album.Tracks, heldSongs));
    }

    private static string[] ArtistKeys(IReadOnlyList<Follow.Follow> followed, IReadOnlyList<WantRow> requested) =>
        [.. followed.Select(follow => Names.Fold(follow.Name)).Concat(requested.Select(want => want.ArtistKey)).Distinct()];

    /// <summary>A requested album with what the artist's cached searches offer of it; kept where none does, so it can be told to be unavailable.</summary>
    private async Task<WantedAlbum?> RequestedAsync(WantRow want, List<SearchRow> answers, CancellationToken cancellationToken)
    {
        if ((await held.FindAsync(want.Artist, want.Title, cancellationToken).ConfigureAwait(false)).Count > 0)
        {
            return null;
        }

        var offers = OffersOf(want.ArtistKey, answers)
            .Where(offer => Names.Fold(offer.Album.Title) == want.TitleKey)
            .ToList();
        return new WantedAlbum(
            want.Artist,
            want.Title,
            want.Year ?? offers.Select(offer => offer.Album.Year).FirstOrDefault(year => year is not null),
            [.. offers.Select(Offer)],
            WantedReason.Requested,
            want.ReleaseGroupId);
    }

    private static WantedAlbum UpgradeRow(UpgradeOffers upgrade)
    {
        var best = upgrade.Offers.OrderByDescending(offer => UpgradeRule.TierOf(offer.Album.Quality)).First();
        return new WantedAlbum(
            upgrade.Held.Artist!,
            upgrade.Held.Title,
            upgrade.Held.Year ?? best.Album.Year,
            [.. upgrade.Offers.Select(Offer)],
            WantedReason.Upgrade,
            Upgrade: new WantedUpgrade(upgrade.Held.AlbumId, upgrade.Held.Format, AudioFormatText.Of(best.Album.Quality)));
    }

    private static WantedOffer Offer(ProviderOffer offer) =>
        new(offer.ProviderId, offer.Album.Id, offer.Album.TrackCount, offer.Album.CoverUrl, offer.Album.Quality, AudioFormatText.Of(offer.Album.Quality));

    /// <summary>Says for each offer whether its provider can download, asking each provider once.</summary>
    private async Task<List<WantedAlbum>> WithDownloadStateAsync(List<WantedAlbum> albums, CancellationToken cancellationToken)
    {
        var canDownload = new Dictionary<string, bool>();
        foreach (var providerId in albums.SelectMany(album => album.Offers).Select(offer => offer.ProviderId).Distinct())
        {
            canDownload[providerId] = providers.Find(providerId) is { } provider
                && (await InfoOrNullAsync(provider, cancellationToken).ConfigureAwait(false))?.CanDownload == true;
        }

        return [.. albums.Select(album => album with { Offers = [.. album.Offers.Select(offer => offer with { CanDownload = canDownload[offer.ProviderId] })] })];
    }

    private static async Task<ProviderInfo?> InfoOrNullAsync(IDownloadProvider provider, CancellationToken cancellationToken)
    {
        try
        {
            return await provider.GetInfoAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (ProviderException)
        {
            return null;
        }
    }

    private IEnumerable<ProviderOffer> OffersOf(string artistKey, List<SearchRow> answers) =>
        answers
            .Where(search => providers.Find(search.ProviderId) is not null)
            .SelectMany(search => JsonSerializer.Deserialize<List<OfferedAlbumSummary>>(search.ResultsJson, ProviderJson.Options)!
                .Where(album => album.Artist is not null && Names.Fold(album.Artist) == artistKey)
                .Select(album => new ProviderOffer(search.ProviderId, album)));

    /// <summary>A date as a provider writes it, "1969" or "1969-09-26": its year.</summary>
    private static int? YearOf(string? date) =>
        date is { Length: >= 4 } && int.TryParse(date.AsSpan(0, 4), out var year) ? year : null;
}
