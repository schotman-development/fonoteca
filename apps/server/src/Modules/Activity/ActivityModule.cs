using Fonoteca.Activity.Storage;
using Fonoteca.Kernel.Events;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Fonoteca.Activity;

/// <summary>What the host calls to have the event log. Modules append to it through the Kernel's <see cref="IEventLog"/>.</summary>
public static class ActivityModule
{
    public static IServiceCollection AddActivity(this IServiceCollection services, string connectionString)
    {
        services.AddDbContextFactory<ActivityDbContext>(builder => ActivityDbContext.Configure(builder, connectionString));
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<ActivityLog>();
        services.AddSingleton<IEventLog>(provider => provider.GetRequiredService<ActivityLog>());
        services.AddSingleton<IActivity>(provider => provider.GetRequiredService<ActivityLog>());
        services.AddSingleton<IEventSource>(provider => provider.GetRequiredService<ActivityLog>());
        return services;
    }

    /// <summary>Brings the tables up to this version, before anything asks of them.</summary>
    public static async Task MigrateActivityAsync(this IServiceProvider services, CancellationToken cancellationToken = default)
    {
        var database = services.GetRequiredService<IDbContextFactory<ActivityDbContext>>();
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await context.Database.MigrateAsync(cancellationToken).ConfigureAwait(false);
    }
}
