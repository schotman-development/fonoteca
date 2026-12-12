using Fonoteca.Acquisition;
using Fonoteca.Acquisition.Download;
using Fonoteca.Acquisition.Upgrade;
using Fonoteca.Activity;
using Fonoteca.Host;
using Fonoteca.Insights;
using Fonoteca.Kernel.Events;
using Fonoteca.Kernel.Facts;
using Fonoteca.Kernel.Jobs;
using Fonoteca.Kernel.NeedsYou;
using Fonoteca.Library;
using Fonoteca.Library.Insights;
using Fonoteca.Library.Playlists;
using Fonoteca.Library.Scan;
using Fonoteca.Library.Similarity;
using Fonoteca.Library.Transcoding;
using Fonoteca.Listening;
using Fonoteca.Listening.ListenBrainz;
using Fonoteca.Listening.Playlists;
using Fonoteca.Mcp;
using Fonoteca.OpenSubsonic;
using Fonoteca.Plugins;
using Fonoteca.Sdk;
using Fonoteca.Similarity;
using Fonoteca.WebApi;

var builder = WebApplication.CreateBuilder(args);

var listeningOptions = builder.Configuration.GetSection("Listening").Get<ListeningOptions>() ?? new ListeningOptions();
var listeningConnection = builder.Configuration.GetConnectionString("Listening")
    ?? throw new InvalidOperationException("ConnectionStrings:Listening names the PostgreSQL database and is not set.");
builder.Services.AddListening(listeningOptions, listeningConnection);

var activityConnection = builder.Configuration.GetConnectionString("Activity")
    ?? throw new InvalidOperationException("ConnectionStrings:Activity names the PostgreSQL database and is not set.");
builder.Services.AddActivity(activityConnection);

var insightsOptions = builder.Configuration.GetSection("Insights").Get<InsightsOptions>() ?? new InsightsOptions();
var insightsConnection = builder.Configuration.GetConnectionString("Insights")
    ?? throw new InvalidOperationException("ConnectionStrings:Insights names the PostgreSQL database and is not set.");
builder.Services.AddInsights(insightsOptions, insightsConnection);
builder.Services.AddSingleton<ILibraryInsights, InsightsFromOutside>();
builder.Services.AddSingleton<ILibraryBiographies, BiographiesFromOutside>();
builder.Services.AddHostedService<InsightsSchedule>();

var similarityOptions = builder.Configuration.GetSection("Similarity").Get<SimilarityOptions>() ?? new SimilarityOptions();
var similarityConnection = builder.Configuration.GetConnectionString("Similarity")
    ?? throw new InvalidOperationException("ConnectionStrings:Similarity names the PostgreSQL database and is not set.");
builder.Services.AddSimilarity(similarityOptions, similarityConnection);
builder.Services.AddSingleton<ISongsToHear, SongsToHearFromLibrary>();
builder.Services.AddSingleton<ISonicSimilarity, SonicSimilarityFromVectors>();
builder.Services.AddSingleton<IScanFinished, ListenAfterScan>();
builder.Services.AddSingleton<IScanFinished, ProbeAfterScan>();
builder.Services.AddHostedService<SimilaritySchedule>();

var pluginsOptions = builder.Configuration.GetSection("Plugins").Get<PluginsOptions>() ?? new PluginsOptions();
var pluginsConnection = builder.Configuration.GetConnectionString("Plugins")
    ?? throw new InvalidOperationException("ConnectionStrings:Plugins names the PostgreSQL database and is not set.");
var plugins = PluginCatalog.Load(pluginsOptions.Path);
builder.Services.AddPlugins(pluginsOptions, pluginsConnection, plugins);
foreach (var provider in plugins.DownloadProviders)
{
    builder.Services.AddSingleton(new NamedDownloadProvider(provider.PluginId, provider.Provider));
}

foreach (var source in plugins.FactSources)
{
    builder.Services.AddSingleton(source.Source);
}

var acquisitionOptions = builder.Configuration.GetSection("Acquisition").Get<AcquisitionOptions>() ?? new AcquisitionOptions();
if (string.IsNullOrWhiteSpace(acquisitionOptions.InboxPath))
{
    throw new InvalidOperationException("Acquisition:InboxPath is not set: it is the folder downloads are fetched to, outside every music root.");
}

var acquisitionConnection = builder.Configuration.GetConnectionString("Acquisition")
    ?? throw new InvalidOperationException("ConnectionStrings:Acquisition names the PostgreSQL database and is not set.");
builder.Services.AddAcquisition(acquisitionOptions, acquisitionConnection);
builder.Services.AddSingleton<IMusicRoots, MusicRootsFromLibrary>();
builder.Services.AddSingleton<IHeldAlbums, HeldAlbumsInLibrary>();
builder.Services.AddSingleton<IHeldQuality, HeldQualityInLibrary>();
builder.Services.AddSingleton<IMusicFiled, ScanAfterFiling>();
builder.Services.AddHostedService<DownloadSchedule>();

var libraryOptions = builder.Configuration.GetSection("Library").Get<LibraryOptions>() ?? new LibraryOptions();
var connectionString = builder.Configuration.GetConnectionString("Library")
    ?? throw new InvalidOperationException("ConnectionStrings:Library names the PostgreSQL database and is not set.");
libraryOptions.AcoustIdApiKey ??= builder.Configuration["Fonoteca:AcoustIdApiKey"];
builder.Services.AddLibrary(libraryOptions, connectionString);
builder.Services.AddSingleton<IPlaylists, PlaylistsInFiles>();
builder.Services.AddSingleton<IBetterQualityOffers, BetterQualityFromAcquisition>();
builder.Services.AddSingleton<IAlbumMoves, ListeningFollowsAlbums>();
builder.Services.AddSingleton<IListenedTracks, ListenedTracksFromLibrary>();
builder.Services.AddHostedService<ListenBrainzSchedule>();
builder.Services.AddHostedService<ScanSchedule>();
builder.Services.AddSingleton<ITranscoder>(
    new FfmpegTranscoder(libraryOptions.FfmpegPath, Environment.ProcessorCount));
builder.Services.AddOpenSubsonic();

builder.Services.AddSingleton(builder.Configuration.GetSection("System").Get<SystemOptions>() ?? new SystemOptions());
builder.Services.AddSingleton<ISystemFacts, SystemFactsFromHost>();
builder.Services.AddSingleton<ScanAsPass>();
builder.Services.AddSingleton<IJobSource>(provider => provider.GetRequiredService<ScanAsPass>());
builder.Services.AddSingleton<IPassRunner>(provider => provider.GetRequiredService<ScanAsPass>());
builder.Services.AddSingleton<FlowRunner>();
builder.Services.AddSingleton<IFlow>(provider => provider.GetRequiredService<FlowRunner>());
builder.Services.AddSingleton<IScanFinished, FlowAfterScan>();
builder.Services.AddSingleton<IPasses, PassesFromModules>();
builder.Services.AddSingleton<INeedsYou, NeedsYouFromModules>();
builder.Services.AddSingleton<IEvents, EventsFromModules>();

// ASP.NET's request log prints the query string, which carries the client's credentials.
builder.Logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning);

// Every query of every scan and request otherwise.
builder.Logging.AddFilter("Microsoft.EntityFrameworkCore.Database.Command", LogLevel.Warning);

var app = builder.Build();
await app.Services.MigrateLibraryAsync().ConfigureAwait(false);
app.MapOpenSubsonic();
app.MapWebApi();
app.MapMcp();
await app.Services.MigrateActivityAsync().ConfigureAwait(false);
await app.Services.MigrateListeningAsync().ConfigureAwait(false);
await app.Services.MigrateInsightsAsync().ConfigureAwait(false);
await app.Services.MigrateSimilarityAsync().ConfigureAwait(false);
await app.Services.MigrateAcquisitionAsync().ConfigureAwait(false);
await app.Services.MigratePluginsAsync().ConfigureAwait(false);
await app.Services.GetRequiredService<IPluginRuntime>().StartAsync(app.Lifetime.ApplicationStopping).ConfigureAwait(false);
if (await app.Services.CreateFirstAdminAsync().ConfigureAwait(false) is { } password)
{
    Console.WriteLine($"First account: user admin, password {password}. It is shown only now.");
}

await app.RunAsync().ConfigureAwait(false);
