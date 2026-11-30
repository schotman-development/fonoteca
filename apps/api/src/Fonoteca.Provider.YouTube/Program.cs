using Fonoteca.Download.Contract;
using Fonoteca.Provider.Hosting;
using Fonoteca.Provider.YouTube;

var builder = WebApplication.CreateBuilder(args);

// Secrets are systemd credentials, never the environment file: a directory of
// one file per key, named as the key is (Provider__Token).
if (Environment.GetEnvironmentVariable("CREDENTIALS_DIRECTORY") is { Length: > 0 } credentials)
{
    builder.Configuration.AddKeyPerFile(credentials, optional: true);
}

var settings = builder.Configuration.GetSection("YouTube").Get<YouTubeSettings>() ?? new YouTubeSettings();
var token = builder.Configuration["Provider:Token"] ?? string.Empty;

builder.Services.ConfigureHttpJsonOptions(json =>
{
    json.SerializerOptions.PropertyNamingPolicy = ContractJson.Options.PropertyNamingPolicy;
    json.SerializerOptions.NumberHandling = ContractJson.Options.NumberHandling;
});

builder.Services.AddMemoryCache();
builder.Services.AddSingleton(settings);
builder.Services.AddSingleton<YtDlp>();
builder.Services.AddSingleton<YouTubeCatalogue>();
builder.Services.AddSingleton<YouTubeDownloads>();

var app = builder.Build();

app.UseBearerGuard(token);

app.Services.GetRequiredService<YouTubeDownloads>().SweepAbandoned();
app.Lifetime.ApplicationStopping.Register(app.Services.GetRequiredService<YouTubeDownloads>().StopAll);

app.MapGet("/health", () => Results.Ok());

app.MapGet(ContractRoutes.Provider, async (YouTubeCatalogue catalogue, CancellationToken cancellationToken) =>
    await catalogue.InfoAsync(cancellationToken).ConfigureAwait(false));

app.MapGet(ContractRoutes.Albums, (string query, int? limit, YouTubeCatalogue catalogue, CancellationToken cancellationToken) =>
    string.IsNullOrWhiteSpace(query)
        ? Task.FromResult(Results.Problem("Give something to search for.", statusCode: 400))
        : Guarded(async () =>
            Results.Ok(await catalogue.SearchAsync(query, Math.Clamp(limit ?? 25, 1, 100), cancellationToken).ConfigureAwait(false))));

app.MapGet("/v1/albums/{id}", (string id, YouTubeCatalogue catalogue, CancellationToken cancellationToken) =>
    Guarded(async () =>
        await catalogue.AlbumAsync(id, cancellationToken).ConfigureAwait(false) is { } album ? Results.Ok(album) : Results.NotFound()));

app.MapPost(ContractRoutes.Downloads, (StartDownloadBody body, YouTubeDownloads downloads, CancellationToken cancellationToken) =>
    !YouTubeAlbums.Id().IsMatch(body.AlbumId ?? string.Empty) || (body.TrackIds?.Any(id => !YouTubeAlbums.Id().IsMatch(id ?? string.Empty)) ?? false)
        ? Task.FromResult(Results.Problem("An album or track id is not one YouTube Music uses.", statusCode: 400))
        : Guarded(async () =>
        await downloads.StartAsync(body, cancellationToken).ConfigureAwait(false) is { } id
            ? Results.Ok(new DownloadStarted(id))
            : Results.NotFound()));

app.MapGet("/v1/downloads/{id}", (string id, YouTubeDownloads downloads) =>
    downloads.Status(id) is { } status ? Results.Ok(status) : Results.NotFound());

app.MapGet("/v1/downloads/{id}/tracks/{trackId}", (string id, string trackId, YouTubeDownloads downloads) =>
    downloads.Track(id, trackId) is { Exists: true } file
        ? Results.File(file.FullName, ContentType(file.Extension), enableRangeProcessing: false)
        : Results.NotFound());

app.MapDelete("/v1/downloads/{id}", (string id, YouTubeDownloads downloads) =>
{
    downloads.Forget(id);

    return Results.NoContent();
});

app.Run();

// yt-dlp missing or hung is the provider being unavailable, not the request being wrong.
static async Task<IResult> Guarded(Func<Task<IResult>> action)
{
    try
    {
        return await action().ConfigureAwait(false);
    }
    catch (YtDlpUnavailableException cause)
    {
        return Results.Problem(cause.Message, statusCode: 503);
    }
}

static string ContentType(string extension) =>
    extension.ToLowerInvariant() switch
    {
        ".opus" or ".ogg" => "audio/ogg",
        ".m4a" => "audio/mp4",
        ".webm" => "audio/webm",
        _ => "application/octet-stream",
    };
