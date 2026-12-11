using Fonoteca.Acquisition.Download;
using Fonoteca.Acquisition.Follow;
using Fonoteca.Acquisition.Storage;
using Fonoteca.Acquisition.Upgrade;
using Fonoteca.Acquisition.Wanted;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Fonoteca.Acquisition;

/// <summary>
/// What the host calls to have albums fetched from providers and filed. The host also registers
/// <see cref="IMusicRoots"/>, <see cref="IHeldAlbums"/>, <see cref="IHeldQuality"/>, <see cref="IMusicFiled"/> and the Kernel's <c>ISystemFacts</c>, and runs
/// <see cref="IDownloadRun"/>.
/// </summary>
public static class AcquisitionModule
{
    public static IServiceCollection AddAcquisition(
        this IServiceCollection services,
        AcquisitionOptions options,
        string connectionString)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddDbContextFactory<AcquisitionDbContext>(builder => AcquisitionDbContext.Configure(builder, connectionString));
        services.AddSingleton(options);

        // A test puts its own handler here first, so no provider is reached.
        services.AddSingleton(services => new Providers(options, services.GetService<HttpMessageHandler>(), services.GetServices<NamedDownloadProvider>()));
        services.AddSingleton<DownloadStore>();
        services.AddSingleton<DownloadWake>();
        services.AddSingleton<Inbox>();
        services.AddSingleton<IDownloads, Downloads>();
        services.AddSingleton<IDownloadRun, DownloadRun>();
        services.AddSingleton<IFollows, FollowStore>();
        services.AddSingleton<WantedStore>();
        services.AddSingleton<UpgradeStore>();
        services.AddSingleton<Wants>();
        services.AddSingleton<Upgrades>();
        services.AddSingleton<IWanted, Wanted.Wanted>();
        return services;
    }

    /// <summary>Brings the tables up to this version, before anything asks of them.</summary>
    public static async Task MigrateAcquisitionAsync(
        this IServiceProvider services,
        CancellationToken cancellationToken = default)
    {
        var database = services.GetRequiredService<IDbContextFactory<AcquisitionDbContext>>();
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await context.Database.MigrateAsync(cancellationToken).ConfigureAwait(false);
    }
}
