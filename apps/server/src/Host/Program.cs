using Fonoteca.Host;
using Fonoteca.Library;
using Fonoteca.Library.Insights;
using Fonoteca.Library.Radio;
using Fonoteca.Library.Scan;
using Fonoteca.Library.Similarity;
using Fonoteca.Library.Transcoding;
using Fonoteca.Listening.Accounts;
using Fonoteca.Listening.Hearts;
using Fonoteca.Listening.Playlists;
using Fonoteca.Listening.PlayQueues;
using Fonoteca.Listening.Plays;
using Fonoteca.OpenSubsonic;

var builder = WebApplication.CreateBuilder(args);

if (!builder.Environment.IsDevelopment())
{
    throw new InvalidOperationException("There are no real accounts yet, so this host runs in Development only.");
}

var listening = new StandInListening(TimeProvider.System);
var playlists = new StandInPlaylists();
var accounts = new StandInAccounts(listening, playlists);
builder.Services.AddSingleton<IAccountAuthentication>(accounts);
builder.Services.AddSingleton<IAccounts>(accounts);
builder.Services.AddSingleton<IAvatars>(accounts);
builder.Services.AddSingleton<ILibraryInsights, StandInInsights>();
builder.Services.AddSingleton<ISonicSimilarity, StandInInsights>();

var libraryOptions = builder.Configuration.GetSection("Library").Get<LibraryOptions>() ?? new LibraryOptions();
var connectionString = builder.Configuration.GetConnectionString("Library")
    ?? throw new InvalidOperationException("ConnectionStrings:Library names the PostgreSQL database and is not set.");
builder.Services.AddLibrary(libraryOptions, connectionString);
builder.Services.AddSingleton<IAlbumMoves>(new ListeningFollowsAlbums(listening));
builder.Services.AddHostedService<ScanSchedule>();
builder.Services.AddSingleton<IRadioStations>(new StandInRadioStations());
builder.Services.AddSingleton<ITranscoder>(
    new FfmpegTranscoder(libraryOptions.FfmpegPath, Environment.ProcessorCount));
builder.Services.AddSingleton<IHearts>(listening);
builder.Services.AddSingleton<IRatings>(listening);
builder.Services.AddSingleton<IPlayHistory>(listening);
builder.Services.AddSingleton<IPlaylists>(playlists);
builder.Services.AddSingleton<IPlayQueues>(listening);
builder.Services.AddOpenSubsonic();

// ASP.NET's request log prints the query string, which carries the client's credentials.
builder.Logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning);

// Every query of every scan and request otherwise.
builder.Logging.AddFilter("Microsoft.EntityFrameworkCore.Database.Command", LogLevel.Warning);

var app = builder.Build();
await app.Services.MigrateLibraryAsync().ConfigureAwait(false);
app.MapOpenSubsonic();
accounts.CreateFirstAccount();
await app.RunAsync().ConfigureAwait(false);
