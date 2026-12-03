using Fonoteca.OpenSubsonic.Authentication;
using Fonoteca.OpenSubsonic.Browsing;
using Fonoteca.OpenSubsonic.SystemInfo;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Fonoteca.OpenSubsonic;

/// <summary>
/// The surface as the host sees it. The host also has to register an
/// <see cref="Fonoteca.Listening.Accounts.IAccountAuthentication"/>, an
/// <see cref="Fonoteca.Library.Browsing.ILibraryFolders"/> and an
/// <see cref="Fonoteca.Library.Browsing.ILibraryCatalogue"/>.
/// </summary>
public static class OpenSubsonicSurface
{
    public static IServiceCollection AddOpenSubsonic(this IServiceCollection services)
    {
        services.AddSingleton<SignInLimiter>();
        services.AddScoped<SubsonicAuthentication>();
        return services;
    }

    public static IEndpointRouteBuilder MapOpenSubsonic(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapSystemEndpoints();
        endpoints.MapBrowsingEndpoints();
        return endpoints;
    }
}
