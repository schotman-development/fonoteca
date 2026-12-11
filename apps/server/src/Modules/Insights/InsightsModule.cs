using Fonoteca.Insights.Sources;
using Fonoteca.Insights.Storage;
using Fonoteca.Sdk;
using Fonoteca.Sdk.MusicBrainz;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace Fonoteca.Insights;

/// <summary>What the host calls to know what other services say of the music.</summary>
public static class InsightsModule
{
    /// <summary>The User-Agent MusicBrainz and ListenBrainz require, as a name and a version.</summary>
    private const string UserAgent = "Fonoteca/1";

    public static IServiceCollection AddInsights(
        this IServiceCollection services,
        InsightsOptions options,
        string connectionString)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddDbContextFactory<InsightsDbContext>(builder => InsightsDbContext.Configure(builder, connectionString));
        services.AddSingleton(options);

        // A test puts its own client here first.
        services.TryAddSingleton(_ => NewClient());
        services.AddSingleton(services => new OutsideHttp(services.GetRequiredService<HttpClient>(), options.RequestGap));
        services.AddSingleton(services => new OutsideSources(
            new MusicBrainz(services.GetRequiredService<OutsideHttp>(), new Uri(options.MusicBrainzUrl)),
            new Wikipedia(
                services.GetRequiredService<OutsideHttp>(),
                new Uri(options.WikidataUrl),
                new Uri(options.WikipediaUrl)),
            [.. services.GetServices<IFactSource>()],
            services.GetRequiredService<ILogger<OutsideSources>>()));
        services.AddSingleton(services => new MusicBrainzCatalogue(
            services.GetRequiredService<OutsideHttp>(),
            new Uri(options.MusicBrainzUrl)));
        services.AddSingleton<IMusicBrainz, MusicBrainzStore>();
        services.AddSingleton<OutsideFactStore>();
        services.AddSingleton<IOutsideFacts>(services => services.GetRequiredService<OutsideFactStore>());
        services.AddSingleton<IOutsideFactsRefresh>(services => services.GetRequiredService<OutsideFactStore>());
        return services;
    }

    /// <summary>Brings the tables up to this version, before anything asks of them.</summary>
    public static async Task MigrateInsightsAsync(
        this IServiceProvider services,
        CancellationToken cancellationToken = default)
    {
        var database = services.GetRequiredService<IDbContextFactory<InsightsDbContext>>();
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await context.Database.MigrateAsync(cancellationToken).ConfigureAwait(false);
    }

    private static HttpClient NewClient()
    {
        var client = new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(20), MaxResponseContentBufferSize = 8 * 1024 * 1024 };
        client.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);
        return client;
    }
}
