using Fonoteca.Library.Browsing;
using Fonoteca.Library.Index;
using Fonoteca.Library.Lists;
using Fonoteca.Library.Radio;
using Fonoteca.Library.Retrieval;
using Fonoteca.Library.Scan;
using Fonoteca.Library.Search;
using Fonoteca.Library.Similarity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Fonoteca.Library;

/// <summary>What the host calls to have a library.</summary>
public static class LibraryModule
{
    public static IServiceCollection AddLibrary(
        this IServiceCollection services,
        LibraryOptions options,
        string connectionString)
    {
        Require(options);
        services.AddDbContextFactory<LibraryDbContext>(builder => LibraryDbContext.Configure(builder, connectionString));
        services.AddSingleton(options);
        services.AddSingleton<ILibraryScan, LibraryScanner>();
        services.AddSingleton<ILibraryCatalogue, LibraryCatalogue>();
        services.AddSingleton<ILibraryFolders, LibraryFolders>();
        services.AddSingleton<ILibraryLists, LibraryLists>();
        services.AddSingleton<ILibraryRecordings, LibraryRecordings>();
        services.AddSingleton<ILibrarySearch, LibrarySearch>();
        services.AddSingleton<ILibraryAudio, LibraryAudio>();
        services.AddSingleton<IMediaFiles, MediaFiles>();
        services.AddSingleton<IPictureScaler, PictureScaler>();
        services.AddSingleton<IRadioStations>(
            new XspfRadioStations(options.Roots.Count == 0 ? null : Path.Combine(options.Roots[0].Path, XspfRadioStations.Folder)));
        return services;
    }

    /// <summary>Brings the index's tables up to this version, before anything asks of them.</summary>
    public static async Task MigrateLibraryAsync(
        this IServiceProvider services,
        CancellationToken cancellationToken = default)
    {
        var database = services.GetRequiredService<IDbContextFactory<LibraryDbContext>>();
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await context.Database.MigrateAsync(cancellationToken).ConfigureAwait(false);
    }

    private static void Require(LibraryOptions options)
    {
        if (options.Roots.Any(root => root.Id <= 0 || root.Name.Length == 0 || !Path.IsPathFullyQualified(root.Path)))
        {
            throw new InvalidOperationException("Every music root needs an id above 0, a name and an absolute path.");
        }

        if (options.Roots.DistinctBy(root => root.Id).Count() != options.Roots.Count)
        {
            throw new InvalidOperationException("Two music roots have the same id.");
        }

        if (options.ScanInterval <= TimeSpan.Zero)
        {
            throw new InvalidOperationException("The scan interval is not a time to wait.");
        }
    }
}
