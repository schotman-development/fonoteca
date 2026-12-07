using Fonoteca.OpenSubsonic.Annotation;
using Fonoteca.OpenSubsonic.Authentication;
using Fonoteca.OpenSubsonic.Browsing;
using Fonoteca.OpenSubsonic.Lists;
using Fonoteca.OpenSubsonic.Playlists;
using Fonoteca.OpenSubsonic.PlayQueues;
using Fonoteca.OpenSubsonic.Radio;
using Fonoteca.OpenSubsonic.Retrieval;
using Fonoteca.OpenSubsonic.Scanning;
using Fonoteca.OpenSubsonic.Searching;
using Fonoteca.OpenSubsonic.Similarity;
using Fonoteca.OpenSubsonic.SystemInfo;
using Fonoteca.OpenSubsonic.Transcoding;
using Fonoteca.OpenSubsonic.Users;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Fonoteca.OpenSubsonic;

/// <summary>
/// The surface as the host sees it. The host also has to register an implementation of
/// <see cref="Fonoteca.Listening.Accounts.IAccountAuthentication"/>, <see cref="Fonoteca.Listening.Accounts.SignInLimiter"/>,
/// <see cref="Fonoteca.Listening.Accounts.IAccounts"/>,
/// <see cref="Fonoteca.Listening.Hearts.IHearts"/>, <see cref="Fonoteca.Listening.Hearts.IRatings"/>,
/// <see cref="Fonoteca.Listening.Plays.IPlayHistory"/>,
/// <see cref="Fonoteca.Listening.Playlists.IPlaylists"/>,
/// <see cref="Fonoteca.Listening.PlayQueues.IPlayQueues"/>,
/// <see cref="Fonoteca.Library.Browsing.ILibraryFolders"/>,
/// <see cref="Fonoteca.Library.Browsing.ILibraryCatalogue"/>,
/// <see cref="Fonoteca.Library.Lists.ILibraryLists"/>,
/// <see cref="Fonoteca.Library.Search.ILibrarySearch"/>,
/// <see cref="Fonoteca.Library.Insights.ILibraryInsights"/>,
/// <see cref="Fonoteca.Library.Retrieval.IMediaFiles"/>,
/// <see cref="Fonoteca.Library.Transcoding.ITranscoder"/>,
/// <see cref="Fonoteca.Library.Similarity.ISonicSimilarity"/>,
/// <see cref="Fonoteca.Library.Scan.ILibraryScan"/>,
/// <see cref="Fonoteca.Library.Radio.IRadioStations"/> and
/// <see cref="Fonoteca.Listening.Accounts.IAvatars"/>.
/// </summary>
public static class OpenSubsonicSurface
{
    public static IServiceCollection AddOpenSubsonic(this IServiceCollection services)
    {
        services.AddScoped<SubsonicAuthentication>();
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<SignedLinks>();
        return services;
    }

    public static IEndpointRouteBuilder MapOpenSubsonic(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapSystemEndpoints();
        endpoints.MapUserEndpoints();
        endpoints.MapBrowsingEndpoints();
        endpoints.MapInformationEndpoints();
        endpoints.MapListEndpoints();
        endpoints.MapSearchEndpoints();
        endpoints.MapPlaylistEndpoints();
        endpoints.MapPlayQueueEndpoints();
        endpoints.MapAnnotationEndpoints();
        endpoints.MapRetrievalEndpoints();
        endpoints.MapHlsEndpoints();
        endpoints.MapTranscodingEndpoints();
        endpoints.MapSonicEndpoints();
        endpoints.MapCoverLinks();
        endpoints.MapScanEndpoints();
        endpoints.MapRadioEndpoints();
        return endpoints;
    }
}
