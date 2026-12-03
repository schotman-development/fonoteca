using System.Globalization;
using System.Text;
using Fonoteca.Library.Radio;
using Fonoteca.Listening.Accounts;
using Fonoteca.OpenSubsonic.Protocol;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Fonoteca.OpenSubsonic.Radio;

/// <summary>
/// The spec's Internet radio category. Everybody lists the stations; only an admin changes them.
/// An update states the whole station, so a home page left out is removed.
/// </summary>
public static class RadioEndpoints
{
    public static void MapRadioEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapSubsonic("getInternetRadioStations", GetStationsAsync);
        endpoints.MapSubsonic("createInternetRadioStation", CreateStationAsync);
        endpoints.MapSubsonic("updateInternetRadioStation", UpdateStationAsync);
        endpoints.MapSubsonic("deleteInternetRadioStation", DeleteStationAsync);
    }

    private static async Task<SubsonicPayload?> GetStationsAsync(SubsonicCall call)
    {
        var stations = await Stations(call).GetAllAsync(call.CancellationToken).ConfigureAwait(false);
        return new("internetRadioStations", new InternetRadioStations
        {
            InternetRadioStation = stations.Select(ToPayload).ToList(),
        });
    }

    private static async Task<SubsonicPayload?> CreateStationAsync(SubsonicCall call)
    {
        call.Demand(AccountRoles.Admin);
        await Stations(call).AddAsync(ReadDetails(call.Parameters), call.CancellationToken).ConfigureAwait(false);
        return null;
    }

    private static async Task<SubsonicPayload?> UpdateStationAsync(SubsonicCall call)
    {
        call.Demand(AccountRoles.Admin);
        var id = call.Parameters.Require("id");
        var isUpdated = await Stations(call)
            .UpdateAsync(id, ReadDetails(call.Parameters), call.CancellationToken)
            .ConfigureAwait(false);
        return isUpdated ? null : throw NoSuchStation();
    }

    private static async Task<SubsonicPayload?> DeleteStationAsync(SubsonicCall call)
    {
        call.Demand(AccountRoles.Admin);
        var id = call.Parameters.Require("id");
        var isDeleted = await Stations(call).DeleteAsync(id, call.CancellationToken).ConfigureAwait(false);
        return isDeleted ? null : throw NoSuchStation();
    }

    // The request says `homepageUrl` and the answer `homePageUrl`, as the spec does.
    private static RadioStationDetails ReadDetails(SubsonicParameters parameters) => new(
        parameters.Require("name"),
        EnsureWebUrl("streamUrl", parameters.Require("streamUrl")),
        parameters.Find("homepageUrl") is { Length: > 0 } homePage ? EnsureWebUrl("homepageUrl", homePage) : null);

    // Clients open these, so nothing that runs script or reads a local file gets in.
    private static string EnsureWebUrl(string parameter, string text) =>
        // Uri trims and escapes these, but the text is stored and handed out as sent.
        !text.EnumerateRunes().Any(IsBlankOrInvisible)
        && Uri.TryCreate(text, UriKind.Absolute, out var url)
        && (url.Scheme == Uri.UriSchemeHttp || url.Scheme == Uri.UriSchemeHttps)
            ? text
            : throw new SubsonicException(SubsonicErrorCode.Generic, $"Parameter is not an http or https URL: {parameter}");

    private static bool IsBlankOrInvisible(Rune rune) =>
        Rune.IsWhiteSpace(rune) || Rune.IsControl(rune) || Rune.GetUnicodeCategory(rune) == UnicodeCategory.Format;

    private static InternetRadioStation ToPayload(RadioStation station) => new()
    {
        Id = station.Id,
        Name = station.Details.Name,
        StreamUrl = station.Details.StreamUrl,
        HomePageUrl = station.Details.HomePageUrl,
        CoverArt = station.CoverId,
    };

    private static SubsonicException NoSuchStation() => SubsonicException.NotFound("Internet radio station");

    private static IRadioStations Stations(SubsonicCall call) =>
        call.Services.GetRequiredService<IRadioStations>();
}
