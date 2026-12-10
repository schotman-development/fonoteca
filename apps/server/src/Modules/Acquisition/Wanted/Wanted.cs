using System.Text.Json;
using Fonoteca.Acquisition.Download;
using Fonoteca.Acquisition.Follow;
using Fonoteca.Acquisition.Storage;
using Fonoteca.Sdk.Downloads;

namespace Fonoteca.Acquisition.Wanted;

internal sealed class Wanted(
    Providers providers,
    IFollows follows,
    WantedStore store,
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
        var searches = await store.FindSearchesAsync([.. followed.Select(follow => Names.Fold(follow.Name))], cancellationToken).ConfigureAwait(false);
        var dismissed = await store.ListDismissedAsync(accountId, cancellationToken).ConfigureAwait(false);
        var dismissedKeys = dismissed.Select(row => (row.ArtistKey, row.TitleKey)).ToHashSet();

        var albums = new List<WantedAlbum>();
        var problems = new List<WantedProblem>();
        foreach (var follow in followed)
        {
            var key = Names.Fold(follow.Name);
            var answers = searches.Where(search => search.ArtistKey == key).ToList();
            problems.AddRange(answers
                .Where(search => search.Problem is not null)
                .Select(search => new WantedProblem(follow.Name, search.ProviderId, search.Problem!)));
            albums.AddRange(await MissingAsync(follow.Name, key, answers, dismissedKeys, cancellationToken).ConfigureAwait(false));
        }

        return new WantedList(
            [.. albums.OrderBy(album => album.Artist, StringComparer.CurrentCultureIgnoreCase).ThenByDescending(album => album.Year).ThenBy(album => album.Title, StringComparer.CurrentCultureIgnoreCase)],
            [.. dismissed.Select(row => new DismissedAlbum(row.Artist, row.Title, row.At))],
            problems,
            searches.Min(search => search.Answered));
    }

    public async Task RefreshAsync(string accountId, CancellationToken cancellationToken)
    {
        var followed = await follows.GetAsync(accountId, cancellationToken).ConfigureAwait(false);
        var known = await store.FindSearchesAsync([.. followed.Select(follow => Names.Fold(follow.Name))], cancellationToken).ConfigureAwait(false);
        var now = time.GetUtcNow();
        foreach (var follow in followed)
        {
            var key = Names.Fold(follow.Name);
            foreach (var providerId in providers.Ids)
            {
                var earlier = known.FirstOrDefault(search => search.ArtistKey == key && search.ProviderId == providerId);
                if (earlier?.Answered is { } answered && now - answered < AnswersKeptFor)
                {
                    continue;
                }

                await AskAsync(follow.Name, key, providerId, now, cancellationToken).ConfigureAwait(false);
            }
        }
    }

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
        try
        {
            var offered = await providers.Find(providerId)!.SearchAsync(artist, SearchResults, cancellationToken).ConfigureAwait(false);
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
        HashSet<(string ArtistKey, string TitleKey)> dismissedKeys,
        CancellationToken cancellationToken)
    {
        var offers = answers
            .Where(search => providers.Find(search.ProviderId) is not null)
            .SelectMany(search => JsonSerializer.Deserialize<List<OfferedAlbumSummary>>(search.ResultsJson, ProviderJson.Options)!
                .Where(album => album.Artist is not null && Names.Fold(album.Artist) == artistKey)
                .Select(album => (search.ProviderId, Album: album)))
            .GroupBy(offer => Names.Fold(offer.Album.Title))
            .Where(group => !dismissedKeys.Contains((artistKey, group.Key)));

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
                [.. group.Select(offer => new WantedOffer(offer.ProviderId, offer.Album.Id, offer.Album.TrackCount, offer.Album.CoverUrl, offer.Album.Quality))]));
        }

        return missing;
    }
}
