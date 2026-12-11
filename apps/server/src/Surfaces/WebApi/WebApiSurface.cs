using Fonoteca.WebApi.Accounts;
using Fonoteca.WebApi.Activity;
using Fonoteca.WebApi.Downloads;
using Fonoteca.WebApi.Facts;
using Fonoteca.WebApi.Following;
using Fonoteca.WebApi.Library;
using Fonoteca.WebApi.Media;
using Fonoteca.WebApi.NeedsYou;
using Fonoteca.WebApi.OpenApi;
using Fonoteca.WebApi.Passes;
using Fonoteca.WebApi.Playlists;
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
/// <see cref="Fonoteca.Library.Retrieval.IPictureScaler"/>, <see cref="Fonoteca.Acquisition.Download.IDownloads"/>, <see cref="Fonoteca.Acquisition.Follow.IFollows"/>, <see cref="Fonoteca.Acquisition.Wanted.IWanted"/> and <see cref="Fonoteca.Plugins.IPlugins"/>, and of the Kernel <see cref="Fonoteca.Kernel.Jobs.IPasses"/>, <see cref="Fonoteca.Kernel.Jobs.IFlow"/>, <see cref="Fonoteca.Kernel.Events.IActivity"/>, <see cref="Fonoteca.Kernel.NeedsYou.INeedsYou"/> and <see cref="Fonoteca.Kernel.Facts.ISystemFacts"/>, <see cref="Fonoteca.Library.Transcoding.ITranscoder"/>, and the playlist files' <see cref="Fonoteca.Library.Playlists.ILibraryPlaylists"/>, <see cref="Fonoteca.Library.Playlists.IPlaylistImprovements"/> and <see cref="Fonoteca.Library.Lists.ILibraryLists"/>.
/// </summary>
public static class WebApiSurface
{
    public static IEndpointRouteBuilder MapWebApi(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapOpenApiEndpoint();
        var api = endpoints.MapGroup("/api").AddEndpointFilter<SameSiteOnlyFilter>();
        api.MapSessionEndpoints();

        var signedIn = api.MapGroup(string.Empty).AddEndpointFilter<SignedInFilter>();
        signedIn.MapAccountEndpoints();
        signedIn.MapAccountAdministrationEndpoints();
        signedIn.MapScanEndpoints();
        signedIn.MapArtistEndpoints();
        signedIn.MapWorkEndpoints();
        signedIn.MapReleaseEndpoints();
        signedIn.MapAlbumEndpoints();
        signedIn.MapFileEndpoints();
        signedIn.MapWritingEndpoints();
        signedIn.MapFileManagerEndpoints();
        signedIn.MapSearchEndpoints();
        signedIn.MapDownloadEndpoints();
        signedIn.MapFollowEndpoints();
        signedIn.MapWantedEndpoints();
        signedIn.MapPluginEndpoints();
        signedIn.MapPassEndpoints();
        signedIn.MapActivityEndpoints();
        signedIn.MapNeedsYouEndpoints();
        signedIn.MapSystemEndpoints();
        signedIn.MapMediaEndpoints();
        signedIn.MapPlaylistEndpoints();
        return endpoints;
    }
}
