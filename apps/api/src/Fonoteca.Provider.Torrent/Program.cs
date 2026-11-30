using Fonoteca.Download.Contract;
using Fonoteca.Provider.Hosting;
using Fonoteca.Provider.Torrent;

var builder = WebApplication.CreateBuilder(args);

// Secrets are systemd credentials, never the environment file: a directory of
// one file per key, named as the key is (Provider__Token, Torrent__ProwlarrApiKey).
if (Environment.GetEnvironmentVariable("CREDENTIALS_DIRECTORY") is { Length: > 0 } credentials)
{
    builder.Configuration.AddKeyPerFile(credentials, optional: true);
}

var settings = builder.Configuration.GetSection("Torrent").Get<TorrentSettings>() ?? new TorrentSettings();
var token = builder.Configuration["Provider:Token"] ?? string.Empty;

builder.Services.ConfigureHttpJsonOptions(json =>
{
    json.SerializerOptions.PropertyNamingPolicy = ContractJson.Options.PropertyNamingPolicy;
    json.SerializerOptions.NumberHandling = ContractJson.Options.NumberHandling;
});

builder.Services.AddMemoryCache();
builder.Services.AddSingleton(settings);

// A torrent link that redirects to a magnet is not followed, and qBittorrent's session cookie lives in the handler.
builder.Services.AddHttpClient<ITorrentIndexer, ProwlarrIndexer>(http =>
{
    if (Uri.TryCreate(settings.ProwlarrUrl.TrimEnd('/') + "/", UriKind.Absolute, out var address)) http.BaseAddress = address;
    http.Timeout = TimeSpan.FromSeconds(30);
}).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });

builder.Services.AddHttpClient<ITorrentClient, QBittorrentClient>(http =>
{
    if (Uri.TryCreate(settings.QBittorrentUrl.TrimEnd('/') + "/", UriKind.Absolute, out var address))
    {
        http.BaseAddress = address;
        http.DefaultRequestHeaders.Referrer = address;
    }

    http.Timeout = TimeSpan.FromSeconds(30);
}).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { UseCookies = true, CookieContainer = new System.Net.CookieContainer() });

builder.Services.AddSingleton<TorrentCatalogue>();
builder.Services.AddSingleton<TorrentDownloads>();

var app = builder.Build();

app.UseBearerGuard(token);

app.MapGet("/health", () => Results.Ok());

app.MapGet(ContractRoutes.Provider, async (TorrentCatalogue catalogue, CancellationToken cancellationToken) =>
    await catalogue.InfoAsync(cancellationToken).ConfigureAwait(false));

app.MapGet(ContractRoutes.Albums, (string query, int? limit, TorrentCatalogue catalogue, CancellationToken cancellationToken) =>
    string.IsNullOrWhiteSpace(query)
        ? Task.FromResult(Results.Problem("Give something to search for.", statusCode: 400))
        : Guarded(async () =>
            Results.Ok(await catalogue.SearchAsync(query, Math.Clamp(limit ?? 25, 1, 100), cancellationToken).ConfigureAwait(false))));

app.MapGet("/v1/albums/{id}", (string id, TorrentCatalogue catalogue, CancellationToken cancellationToken) =>
    Guarded(async () =>
        await catalogue.AlbumAsync(id, cancellationToken).ConfigureAwait(false) is { } album ? Results.Ok(album) : Results.NotFound()));

app.MapPost(ContractRoutes.Downloads, (StartDownloadBody body, TorrentDownloads downloads, CancellationToken cancellationToken) =>
    !TorrentCatalogue.IsInfoHash(body.AlbumId) || (body.TrackIds?.Any(id => !TorrentDownloads.IsTrackId(id)) ?? false)
        ? Task.FromResult(Results.Problem("An album or track id is not one this provider issued.", statusCode: 400))
        : Guarded(async () =>
            await downloads.StartAsync(body, cancellationToken).ConfigureAwait(false) is { } id
                ? Results.Ok(new DownloadStarted(id))
                : Results.NotFound()));

app.MapGet("/v1/downloads/{id}", (string id, TorrentDownloads downloads, CancellationToken cancellationToken) =>
    Guarded(async () =>
        await downloads.StatusAsync(id, cancellationToken).ConfigureAwait(false) is { } status ? Results.Ok(status) : Results.NotFound()));

app.MapGet("/v1/downloads/{id}/tracks/{trackId}", (string id, string trackId, TorrentDownloads downloads, CancellationToken cancellationToken) =>
    !TorrentDownloads.IsTrackId(trackId)
        ? Task.FromResult(Results.NotFound())
        : Guarded(async () =>
            await downloads.TrackAsync(id, trackId, cancellationToken).ConfigureAwait(false) is { } file
                ? Results.File(file.FullName, ContentType(file.Extension), enableRangeProcessing: false)
                : Results.NotFound()));

app.MapDelete("/v1/downloads/{id}", (string id, TorrentDownloads downloads, CancellationToken cancellationToken) =>
    Guarded(async () =>
    {
        await downloads.ForgetAsync(id, cancellationToken).ConfigureAwait(false);

        return Results.NoContent();
    }));

app.Run();

// The indexer or the client unreachable is the provider being unavailable, not the request being wrong.
static async Task<IResult> Guarded(Func<Task<IResult>> action)
{
    try
    {
        return await action().ConfigureAwait(false);
    }
    catch (Exception cause) when (cause is TorrentUnavailableException or System.Text.Json.JsonException)
    {
        return Results.Problem(cause.Message, statusCode: 503);
    }
}

static string ContentType(string extension) =>
    extension.ToLowerInvariant() switch
    {
        ".flac" => "audio/flac",
        ".mp3" => "audio/mpeg",
        ".m4a" or ".alac" => "audio/mp4",
        ".ogg" or ".opus" => "audio/ogg",
        ".wav" => "audio/wav",
        _ => "application/octet-stream",
    };
