using Fonoteca.Domain.Abstractions;
using Fonoteca.Download.Contract;
using Fonoteca.Provider.Hosting;
using Fonoteca.Provider.Qobuz;
using Fonoteca.Providers;
using Fonoteca.Providers.Qobuz;

var builder = WebApplication.CreateBuilder(args);

// Secrets are systemd credentials, never the environment file: a directory of
// one file per key, named as the key is (Qobuz__AppSecret).
if (Environment.GetEnvironmentVariable("CREDENTIALS_DIRECTORY") is { Length: > 0 } credentials)
{
    builder.Configuration.AddKeyPerFile(credentials, optional: true);
}

var settings = builder.Configuration.GetSection("Qobuz").Get<QobuzSettings>() ?? new QobuzSettings();
var token = builder.Configuration["Provider:Token"] ?? string.Empty;

builder.Services.ConfigureHttpJsonOptions(json =>
{
    json.SerializerOptions.PropertyNamingPolicy = ContractJson.Options.PropertyNamingPolicy;
    json.SerializerOptions.NumberHandling = ContractJson.Options.NumberHandling;
});

builder.Services.AddSingleton(settings);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddQobuz(options =>
{
    options.AppId = settings.AppId;
    options.AppSecret = settings.AppSecret;
    options.UserAuthToken = settings.UserAuthToken;
    options.FormatId = settings.FormatId;
    options.MinimumRequestInterval = TimeSpan.FromMilliseconds(Math.Clamp(settings.MinRequestIntervalMs, 0, 60_000));
});
builder.Services.AddSingleton<QobuzCatalogue>();
builder.Services.AddSingleton<QobuzTracks>();

var app = builder.Build();

app.UseBearerGuard(token);

app.MapGet("/health", () => Results.Ok());

app.MapGet(ContractRoutes.Provider, (QobuzCatalogue catalogue) => catalogue.Info());

app.MapGet(ContractRoutes.Albums, async (string query, int? limit, QobuzCatalogue catalogue, CancellationToken cancellationToken) =>
{
    if (string.IsNullOrWhiteSpace(query)) return Results.Problem("Give something to search for.", statusCode: 400);

    try
    {
        return Results.Ok(await catalogue.SearchAsync(query, Math.Clamp(limit ?? 25, 1, 100), cancellationToken).ConfigureAwait(false));
    }
    catch (ProviderException cause)
    {
        return QobuzTracks.Problem(cause);
    }
});

app.MapGet("/v1/albums/{id}", async (string id, QobuzCatalogue catalogue, CancellationToken cancellationToken) =>
{
    try
    {
        return await catalogue.AlbumAsync(id, cancellationToken).ConfigureAwait(false) is { } album
            ? Results.Ok(album)
            : Results.NotFound();
    }
    catch (ProviderException cause)
    {
        return QobuzTracks.Problem(cause);
    }
});

app.MapPost(ContractRoutes.Downloads, async (StartDownloadBody body, QobuzCatalogue catalogue, CancellationToken cancellationToken) =>
{
    try
    {
        // Asked for here so a wrong id fails the request, not a later poll.
        return await catalogue.AlbumAsync(body.AlbumId, cancellationToken).ConfigureAwait(false) is null
            ? Results.NotFound()
            : Results.Ok(new DownloadStarted(QobuzCatalogue.DownloadId(body.AlbumId, body.TrackIds)));
    }
    catch (ProviderException cause)
    {
        return QobuzTracks.Problem(cause);
    }
});

app.MapGet("/v1/downloads/{id}", async (string id, QobuzCatalogue catalogue, CancellationToken cancellationToken) =>
{
    try
    {
        return await catalogue.StatusAsync(id, cancellationToken).ConfigureAwait(false) is { } status
            ? Results.Ok(status)
            : Results.NotFound();
    }
    catch (ProviderException cause)
    {
        return QobuzTracks.Problem(cause);
    }
});

app.MapGet("/v1/downloads/{id}/tracks/{trackId}", async (
    string id, string trackId, HttpContext http, QobuzTracks tracks, CancellationToken cancellationToken) =>
{
    try
    {
        var audio = await tracks.AudioAsync(trackId, cancellationToken).ConfigureAwait(false);

        // 404 is the contract's "this track is not on offer", with the reason.
        if (audio.Url is not { } url) return Results.Problem(audio.Refusal ?? "Qobuz offers no audio.", statusCode: 404);

        var upstream = await tracks.OpenAsync(url.Url, cancellationToken).ConfigureAwait(false);

        http.Response.RegisterForDispose(upstream);

        if (upstream.Content.Headers.ContentLength is not { } length)
        {
            return Results.Problem("Qobuz sent a track with no length.", statusCode: 503);
        }

        http.Response.ContentLength = length;

        return Results.Stream(
            await upstream.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false),
            url.MimeType ?? "application/octet-stream");
    }
    catch (ProviderException cause)
    {
        return QobuzTracks.Problem(cause);
    }
});

// Nothing is held between requests, so there is nothing to forget.
app.MapDelete("/v1/downloads/{id}", () => Results.NoContent());

app.Run();
