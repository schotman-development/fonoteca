using Fonoteca.Host;
using Fonoteca.Insights;
using Fonoteca.Library;
using Fonoteca.Library.Insights;
using Fonoteca.Library.Scan;
using Fonoteca.Library.Similarity;
using Fonoteca.Library.Transcoding;
using Fonoteca.Listening;
using Fonoteca.Listening.ListenBrainz;
using Fonoteca.OpenSubsonic;

var builder = WebApplication.CreateBuilder(args);

var listeningOptions = builder.Configuration.GetSection("Listening").Get<ListeningOptions>() ?? new ListeningOptions();
var listeningConnection = builder.Configuration.GetConnectionString("Listening")
    ?? throw new InvalidOperationException("ConnectionStrings:Listening names the PostgreSQL database and is not set.");
builder.Services.AddListening(listeningOptions, listeningConnection);
builder.Services.AddSingleton<ISonicSimilarity, StandInSonicSimilarity>();

var insightsOptions = builder.Configuration.GetSection("Insights").Get<InsightsOptions>() ?? new InsightsOptions();
var insightsConnection = builder.Configuration.GetConnectionString("Insights")
    ?? throw new InvalidOperationException("ConnectionStrings:Insights names the PostgreSQL database and is not set.");
builder.Services.AddInsights(insightsOptions, insightsConnection);
builder.Services.AddSingleton<ILibraryInsights, InsightsFromOutside>();
builder.Services.AddHostedService<InsightsSchedule>();

var libraryOptions = builder.Configuration.GetSection("Library").Get<LibraryOptions>() ?? new LibraryOptions();
var connectionString = builder.Configuration.GetConnectionString("Library")
    ?? throw new InvalidOperationException("ConnectionStrings:Library names the PostgreSQL database and is not set.");
builder.Services.AddLibrary(libraryOptions, connectionString);
builder.Services.AddSingleton<IAlbumMoves, ListeningFollowsAlbums>();
builder.Services.AddSingleton<IListenedTracks, ListenedTracksFromLibrary>();
builder.Services.AddHostedService<ListenBrainzSchedule>();
builder.Services.AddHostedService<ScanSchedule>();
builder.Services.AddSingleton<ITranscoder>(
    new FfmpegTranscoder(libraryOptions.FfmpegPath, Environment.ProcessorCount));
builder.Services.AddOpenSubsonic();

// ASP.NET's request log prints the query string, which carries the client's credentials.
builder.Logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning);

// Every query of every scan and request otherwise.
builder.Logging.AddFilter("Microsoft.EntityFrameworkCore.Database.Command", LogLevel.Warning);

var app = builder.Build();
await app.Services.MigrateLibraryAsync().ConfigureAwait(false);
app.MapOpenSubsonic();
await app.Services.MigrateListeningAsync().ConfigureAwait(false);
await app.Services.MigrateInsightsAsync().ConfigureAwait(false);
if (await app.Services.CreateFirstAdminAsync().ConfigureAwait(false) is { } password)
{
    Console.WriteLine($"First account: user admin, password {password}. It is shown only now.");
}

await app.RunAsync().ConfigureAwait(false);
