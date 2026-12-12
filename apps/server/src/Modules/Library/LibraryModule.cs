using Fonoteca.Kernel.Events;
using Fonoteca.Kernel.Jobs;
using Fonoteca.Kernel.NeedsYou;
using Fonoteca.Library.Attribution;
using Fonoteca.Library.Browsing;
using Fonoteca.Library.Catalogue;
using Fonoteca.Library.Catalogue.MusicBrainz;
using Fonoteca.Library.Duplicates;
using Fonoteca.Library.Enrichment;
using Fonoteca.Library.Identify;
using Fonoteca.Library.Identify.Recognition;
using Fonoteca.Library.Incomplete;
using Fonoteca.Library.Index;
using Fonoteca.Library.Lists;
using Fonoteca.Library.Needs;
using Fonoteca.Library.Organise;
using Fonoteca.Library.Playlists;
using Fonoteca.Library.Quality;
using Fonoteca.Library.Quality.Analysis;
using Fonoteca.Library.Quality.Integrity;
using Fonoteca.Library.Radio;
using Fonoteca.Library.Retrieval;
using Fonoteca.Library.Scan;
using Fonoteca.Library.Search;
using Fonoteca.Library.Similarity;
using Fonoteca.Library.Statistics;
using Fonoteca.Library.Works;
using Fonoteca.Library.Writing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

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
        services.AddSingleton<ILibraryArtists, LibraryArtists>();
        services.AddSingleton<ILibraryAlbums, LibraryAlbums>();
        services.AddSingleton<ILibraryWorks, LibraryWorks>();
        services.AddSingleton<ILibraryComposers, LibraryComposers>();
        services.AddSingleton<ILibraryHeldQuality, LibraryHeldQuality>();
        services.AddSingleton<ILibrarySongs, LibrarySongs>();
        services.AddSingleton<ILibraryFiles, LibraryFiles>();
        services.AddSingleton<ILibraryFind, LibraryFind>();
        services.AddSingleton<ILibraryStatistics, LibraryStatistics>();
        services.AddSingleton<ILibraryMusicBrainz, LibraryMusicBrainz>();
        services.AddSingleton<ILibraryReleaseCalendar, LibraryReleaseCalendar>();
        services.AddSingleton<IMediaFiles, MediaFiles>();
        services.AddSingleton<FileWriteLock>();
        services.AddSingleton<LibraryWriting>();
        services.AddSingleton<ILibraryWriting>(provider => provider.GetRequiredService<LibraryWriting>());
        services.AddSingleton<IEventUndo>(provider => provider.GetRequiredService<LibraryWriting>());
        services.AddSingleton<JournalAnnouncer>();
        services.AddSingleton<FileManager>();
        services.AddSingleton<IFileManager>(provider => provider.GetRequiredService<FileManager>());
        services.AddSingleton<IFolderFiling>(provider => provider.GetRequiredService<LibraryWriting>());
        services.AddSingleton<IUnidentifiedFolders, LibraryUnidentifiedFolders>();
        services.AddSingleton<IDuplicates, LibraryDuplicates>();
        services.AddSingleton<IIncompleteAlbums, LibraryIncompleteAlbums>();
        services.AddSingleton<IDamagedFiles, LibraryDamagedFiles>();
        services.AddSingleton<LibraryIntegrity>();
        services.AddSingleton<ILibraryIntegrity>(provider => provider.GetRequiredService<LibraryIntegrity>());
        services.AddSingleton<IJobSource>(provider => provider.GetRequiredService<LibraryIntegrity>());
        services.AddSingleton<IPassRunner>(provider => provider.GetRequiredService<LibraryIntegrity>());
        services.AddSingleton<LibraryAnalysis>();
        services.AddSingleton<IJobSource>(provider => provider.GetRequiredService<LibraryAnalysis>());
        services.AddSingleton<IPassRunner>(provider => provider.GetRequiredService<LibraryAnalysis>());
        services.AddSingleton<LibraryIdentification>();
        services.AddSingleton<IJobSource>(provider => provider.GetRequiredService<LibraryIdentification>());
        services.AddSingleton<IPassRunner>(provider => provider.GetRequiredService<LibraryIdentification>());
        services.AddSingleton<LibraryEnrichment>();
        services.AddSingleton<IJobSource>(provider => provider.GetRequiredService<LibraryEnrichment>());
        services.AddSingleton<IPassRunner>(provider => provider.GetRequiredService<LibraryEnrichment>());
        services.AddSingleton<LibraryAttribution>();
        services.AddSingleton<IJobSource>(provider => provider.GetRequiredService<LibraryAttribution>());
        services.AddSingleton<IPassRunner>(provider => provider.GetRequiredService<LibraryAttribution>());
        services.AddSingleton<LibraryTagWrite>();
        services.AddSingleton<IJobSource>(provider => provider.GetRequiredService<LibraryTagWrite>());
        services.AddSingleton<IPassRunner>(provider => provider.GetRequiredService<LibraryTagWrite>());
        services.AddSingleton<INeedsYouSource, LibraryNeeds>();
        services.AddSingleton<IPictureScaler, PictureScaler>();
        AddPlaylists(services, options);
        services.AddSingleton<IRadioStations>(
            new XspfRadioStations(options.Roots.Count == 0 ? null : Path.Combine(options.Roots[0].Path, XspfRadioStations.Folder)));
        return services;
    }

    private static void AddPlaylists(IServiceCollection services, LibraryOptions options)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton(new PlaylistPlaces([.. options.Roots]));
        services.AddSingleton<PlaylistFiles>();
        services.AddSingleton<PlaylistWrites>();
        services.AddSingleton<SmartSongs>();
        services.AddSingleton<PlaylistResolver>();
        services.AddSingleton<PlaylistEntries>();
        services.AddSingleton<ILibraryPlaylists, LibraryPlaylists>();
        services.AddSingleton<IPlaylistImprovements, LibraryPlaylistImprovements>();
        services.AddSingleton<IScanFinished, PlaylistRefresh>();
        services.AddSingleton<IBetterQualityOffers, NoBetterQualityOffers>();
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

        if (options.TrashPath is { } trash
            && (!Path.IsPathFullyQualified(trash) || options.Roots.Any(root => Overlaps(root.Path, trash))))
        {
            throw new InvalidOperationException("The trash folder must be an absolute path with no music root in it or around it.");
        }

        if (options.ScanInterval <= TimeSpan.Zero)
        {
            throw new InvalidOperationException("The scan interval is not a time to wait.");
        }
    }

    private static bool Overlaps(string first, string second)
    {
        var one = Path.TrimEndingDirectorySeparator(Path.GetFullPath(first)) + Path.DirectorySeparatorChar;
        var other = Path.TrimEndingDirectorySeparator(Path.GetFullPath(second)) + Path.DirectorySeparatorChar;
        return one.StartsWith(other, StringComparison.Ordinal) || other.StartsWith(one, StringComparison.Ordinal);
    }
}
