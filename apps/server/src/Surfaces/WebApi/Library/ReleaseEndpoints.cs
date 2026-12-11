using System.Globalization;
using Fonoteca.Acquisition.Follow;
using Fonoteca.Acquisition.Wanted;
using Fonoteca.Library.Catalogue.MusicBrainz;
using Fonoteca.WebApi.Accounts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Fonoteca.WebApi.Library;

/// <summary>The Home release calendar: dated releases of the artists the library holds or the caller follows, past and upcoming.</summary>
internal static class ReleaseEndpoints
{
    public const int DaysBack = 28;
    public const int DaysAhead = 180;
    public const int MostDaysAsked = 366;

    public static void MapReleaseEndpoints(this IEndpointRouteBuilder api) =>
        api.MapGet("/library/releases", GetAsync).Produces<ReleaseCalendarAnswer>();

    private static async Task<IResult> GetAsync(
        string? from,
        string? to,
        HttpContext context,
        ILibraryReleaseCalendar calendar,
        IFollows follows,
        IWanted wanted,
        TimeProvider clock)
    {
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        if (!TryDate(from, today.AddDays(-DaysBack), out var first) || !TryDate(to, today.AddDays(DaysAhead), out var last))
        {
            return Problems.Refused(StatusCodes.Status400BadRequest, "A date is yyyy-MM-dd");
        }

        if (last < first || last.DayNumber - first.DayNumber > MostDaysAsked)
        {
            return Problems.Refused(StatusCodes.Status400BadRequest, $"The span runs forward and is at most {MostDaysAsked} days");
        }

        var accountId = CatalogueRequest.AccountIdOf(context);
        var followed = (await follows.GetAsync(accountId, context.RequestAborted).ConfigureAwait(false)).Select(follow => follow.Name).ToList();
        var wantedByCaller = (await wanted.GetAsync(accountId, context.RequestAborted).ConfigureAwait(false))
            .Albums
            .Select(album => new WantedRelease(album.Artist, album.Title))
            .ToList();
        return Results.Ok(await calendar
            .GetAsync(new ReleaseCalendarQuery(CatalogueRequest.ScopeOf(context), followed, wantedByCaller, first, last, today), context.RequestAborted)
            .ConfigureAwait(false));
    }

    private static bool TryDate(string? raw, DateOnly fallback, out DateOnly date)
    {
        date = fallback;
        return string.IsNullOrEmpty(raw) || DateOnly.TryParseExact(raw, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date);
    }
}
