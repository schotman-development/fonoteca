using Fonoteca.Similarity.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Fonoteca.Similarity;

/// <summary>What the host calls to have songs that sound alike.</summary>
public static class SimilarityModule
{
    public static IServiceCollection AddSimilarity(
        this IServiceCollection services,
        SimilarityOptions options,
        string connectionString)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddDbContextFactory<SimilarityDbContext>(builder => SimilarityDbContext.Configure(builder, connectionString));
        services.AddSingleton(options);
        services.TryAddSingleton<IEmbedder, EssentiaEmbedder>();
        services.AddSingleton<ISonicListening, SonicListening>();
        services.AddSingleton<ISonicVectors, SonicVectors>();
        return services;
    }

    /// <summary>Brings the tables up to this version, before anything asks of them.</summary>
    public static async Task MigrateSimilarityAsync(
        this IServiceProvider services,
        CancellationToken cancellationToken = default)
    {
        var database = services.GetRequiredService<IDbContextFactory<SimilarityDbContext>>();
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await context.Database.MigrateAsync(cancellationToken).ConfigureAwait(false);
    }
}
