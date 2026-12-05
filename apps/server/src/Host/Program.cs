using Fonoteca.Host;
using Fonoteca.Library.Browsing;
using Fonoteca.Library.Insights;
using Fonoteca.Library.Lists;
using Fonoteca.Library.Radio;
using Fonoteca.Library.Retrieval;
using Fonoteca.Library.Scan;
using Fonoteca.Library.Search;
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
var library = new StandInLibrary();
builder.Services.AddSingleton<ILibraryFolders>(library);
builder.Services.AddSingleton<ILibraryCatalogue>(library);
builder.Services.AddSingleton<ILibraryLists>(library);
builder.Services.AddSingleton<ILibrarySearch>(library);
builder.Services.AddSingleton<IMediaFiles>(library);
builder.Services.AddSingleton<ILibraryInsights>(library);
builder.Services.AddSingleton<ILibraryScan>(library);
builder.Services.AddSingleton<ISonicSimilarity>(library);
builder.Services.AddSingleton<IRadioStations>(new StandInRadioStations());
builder.Services.AddSingleton<ITranscoder>(
    new FfmpegTranscoder(builder.Configuration["Ffmpeg"] ?? "ffmpeg", Environment.ProcessorCount));
builder.Services.AddSingleton<IHearts>(listening);
builder.Services.AddSingleton<IRatings>(listening);
builder.Services.AddSingleton<IPlayHistory>(listening);
builder.Services.AddSingleton<IPlaylists>(playlists);
builder.Services.AddSingleton<IPlayQueues>(listening);
builder.Services.AddOpenSubsonic();

// ASP.NET's request log prints the query string, which carries the client's credentials.
builder.Logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning);

var app = builder.Build();
app.MapOpenSubsonic();
accounts.CreateFirstAccount();
app.Run();
