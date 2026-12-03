using Fonoteca.Host;
using Fonoteca.Library.Browsing;
using Fonoteca.Library.Lists;
using Fonoteca.Library.Retrieval;
using Fonoteca.Library.Search;
using Fonoteca.Library.Transcoding;
using Fonoteca.Listening.Accounts;
using Fonoteca.Listening.Hearts;
using Fonoteca.Listening.Playlists;
using Fonoteca.Listening.Plays;
using Fonoteca.OpenSubsonic;

var builder = WebApplication.CreateBuilder(args);

if (!builder.Environment.IsDevelopment())
{
    throw new InvalidOperationException("There are no real accounts yet, so this host runs in Development only.");
}

var account = StandInAccount.Create();
builder.Services.AddSingleton<IAccountAuthentication>(account);
builder.Services.AddSingleton<IAvatars>(account);
var library = new StandInLibrary();
builder.Services.AddSingleton<ILibraryFolders>(library);
builder.Services.AddSingleton<ILibraryCatalogue>(library);
builder.Services.AddSingleton<ILibraryLists>(library);
builder.Services.AddSingleton<ILibrarySearch>(library);
builder.Services.AddSingleton<IMediaFiles>(library);
builder.Services.AddSingleton<ITranscoder>(
    new FfmpegTranscoder(builder.Configuration["Ffmpeg"] ?? "ffmpeg", Environment.ProcessorCount));
var listening = new StandInListening(TimeProvider.System);
builder.Services.AddSingleton<IHearts>(listening);
builder.Services.AddSingleton<IRatings>(listening);
builder.Services.AddSingleton<IPlayHistory>(listening);
builder.Services.AddSingleton<IPlaylists>(new StandInPlaylists());
builder.Services.AddOpenSubsonic();

// ASP.NET's request log prints the query string, which carries the client's credentials.
builder.Logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning);

var app = builder.Build();
app.MapOpenSubsonic();
account.Announce();
app.Run();
