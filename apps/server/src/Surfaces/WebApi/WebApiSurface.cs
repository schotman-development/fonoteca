using Fonoteca.WebApi.Accounts;
using Fonoteca.WebApi.Downloads;
using Fonoteca.WebApi.Following;
using Fonoteca.WebApi.Library;
using Fonoteca.WebApi.Plugins;
using Fonoteca.WebApi.Session;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Fonoteca.WebApi;

/// <summary>
/// The surface as the host sees it. The host registers what the OpenSubsonic surface needs of the
/// Listening and Library modules, and <see cref="Fonoteca.Listening.Accounts.ISessions"/>,
/// <see cref="Fonoteca.Listening.Accounts.IApiKeys"/>, <see cref="Fonoteca.Listening.Accounts.IAvatars"/>,
/// <see cref="Fonoteca.Listening.ListenBrainz.IListenBrainzLinks"/>,
/// <see cref="Fonoteca.Listening.ListenBrainz.IListenBrainzImport"/> and
/// <see cref="Fonoteca.Library.Retrieval.IPictureScaler"/>, <see cref="Fonoteca.Acquisition.Download.IDownloads"/>, <see cref="Fonoteca.Acquisition.Follow.IFollows"/>, <see cref="Fonoteca.Acquisition.Wanted.IWanted"/> and <see cref="Fonoteca.Plugins.IPlugins"/>.
/// </summary>
public static class WebApiSurface
{
    public static IEndpointRouteBuilder MapWebApi(this IEndpointRouteBuilder endpoints)
    {
        var api = endpoints.MapGroup("/api").AddEndpointFilter<SameSiteOnlyFilter>();
        api.MapSessionEndpoints();

        var signedIn = api.MapGroup(string.Empty).AddEndpointFilter<SignedInFilter>();
        signedIn.MapAccountEndpoints();
        signedIn.MapAccountAdministrationEndpoints();
        signedIn.MapScanEndpoints();
        signedIn.MapDownloadEndpoints();
        signedIn.MapFollowEndpoints();
        signedIn.MapWantedEndpoints();
        signedIn.MapPluginEndpoints();
        return endpoints;
    }
}
