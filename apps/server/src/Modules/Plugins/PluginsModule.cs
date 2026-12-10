using Fonoteca.Plugins.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Fonoteca.Plugins;

/// <summary>
/// What the host calls to have plugins. The host loads the <see cref="PluginCatalog"/> first, since what
/// the plugins add must be registered with the modules that use it before the host is built.
/// </summary>
public static class PluginsModule
{
    public static IServiceCollection AddPlugins(
        this IServiceCollection services,
        PluginsOptions options,
        string connectionString,
        PluginCatalog catalog)
    {
        services.AddDbContextFactory<PluginsDbContext>(builder => PluginsDbContext.Configure(builder, connectionString));
        services.AddSingleton(catalog);
        services.AddSingleton(new SettingsVault(options.ReadSecretKey()));
        services.AddSingleton<PluginService>();
        services.AddSingleton<IPlugins>(services => services.GetRequiredService<PluginService>());
        services.AddSingleton<IPluginRuntime>(services => services.GetRequiredService<PluginService>());
        return services;
    }

    /// <summary>Brings the tables up to this version, before anything asks of them.</summary>
    public static async Task MigratePluginsAsync(this IServiceProvider services, CancellationToken cancellationToken = default)
    {
        var database = services.GetRequiredService<IDbContextFactory<PluginsDbContext>>();
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await context.Database.MigrateAsync(cancellationToken).ConfigureAwait(false);
    }
}
