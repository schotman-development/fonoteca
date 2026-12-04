using System.Globalization;
using Fonoteca.Library.Retrieval;
using Fonoteca.OpenSubsonic.Protocol;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Fonoteca.OpenSubsonic.Retrieval;

/// <summary>
/// A cover at a signed address, for the image URLs a client loads without signing in. It shows what
/// the account it names may see when it is followed.
/// </summary>
internal static class CoverLinks
{
    private const string Method = "coverLink.view";

    public static void MapCoverLinks(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapSubsonicLink(Method, GetCoverAsync);

    public static string To(SubsonicCall call, string coverId, int pixels) =>
        call.RestAddress + call.Services.GetRequiredService<SignedLinks>().To(
            Method,
            [.. SignedLinks.Of(call.Account), ("id", coverId), ("size", pixels.ToString(CultureInfo.InvariantCulture))]);

    private static async Task<IResult> GetCoverAsync(
        SubsonicParameters parameters,
        IServiceProvider services,
        CancellationToken cancellationToken)
    {
        var values = services.GetRequiredService<SignedLinks>()
            .Read(Method, parameters, "user", "account", "id", "size");
        var account = await SignedLinks.FindAccountAsync(services, values[0], values[1], cancellationToken)
            .ConfigureAwait(false);
        var cover = await services.GetRequiredService<IMediaFiles>()
            .FindCoverAsync(
                values[2],
                int.Parse(values[3], CultureInfo.InvariantCulture),
                new(account.MusicRootIds),
                cancellationToken)
            .ConfigureAwait(false)
            ?? throw SubsonicException.NotFound("Cover art");
        return Results.Bytes(cover.Content, cover.ContentType, lastModified: cover.Changed);
    }
}
