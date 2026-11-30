using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Fonoteca.Api.Acquisition;
using Fonoteca.Api.Configuration;
using Fonoteca.Api.Endpoints;
using Fonoteca.Api.Library;
using Fonoteca.Api.Listening;
using Fonoteca.Api.Mcp;
using Fonoteca.Api.Realtime;
using Fonoteca.Api.Startup;
using Fonoteca.Api.Subsonic;
using Fonoteca.Data;
using Fonoteca.Domain.Abstractions;
using Fonoteca.Domain.Events;
using Fonoteca.Ingest;
using Fonoteca.Providers;
using Fonoteca.Tagging;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using ModelContextProtocol.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

// ---------------------------------------------------------------------------
// Configuration — validated before the host starts.
// ---------------------------------------------------------------------------

builder.Services
    .AddOptions<FonotecaOptions>()
    .Bind(builder.Configuration.GetSection(FonotecaOptions.SectionName))
    .ValidateDataAnnotations()
    // Fail at startup rather than at first use. A misconfigured library path
    // discovered three hours into a scan is a much worse failure.
    .ValidateOnStart();

// The same settings again, read eagerly, because service registration happens
// before there is a container to resolve IOptions from. It is a copy used only
// for wiring: the validated instance above is still what the application reads
// at runtime, and a value bad enough to matter stops the host from starting
// either way.
var fonoteca = builder.Configuration
    .GetSection(FonotecaOptions.SectionName)
    .Get<FonotecaOptions>() ?? new FonotecaOptions();

// ---------------------------------------------------------------------------
// Persistence
// ---------------------------------------------------------------------------

var connectionString = builder.Configuration.GetConnectionString("Fonoteca")
    ?? throw new InvalidOperationException(
        "ConnectionStrings:Fonoteca is not configured. See compose.yaml and .env.example.");

builder.Services.AddDbContext<FonotecaDbContext>(options =>
{
    options.UseNpgsql(connectionString, npgsql =>
    {
        npgsql.MigrationsAssembly(typeof(FonotecaDbContext).Assembly.FullName);
        npgsql.EnableRetryOnFailure(maxRetryCount: 3, TimeSpan.FromSeconds(5), null);
    });

    if (builder.Environment.IsDevelopment()) options.EnableDetailedErrors();
});

// ---------------------------------------------------------------------------
// Domain seams. Each has exactly one production implementation; tests
// substitute their own. ICallerContext is the signed-in account (ADR 0018).
// ---------------------------------------------------------------------------

builder.Services.AddSingleton<IClock, SystemClock>();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICallerContext, AccountCallerContext>();

// The library root is configuration, so the store is built from it rather than
// resolved by convention. Registered twice on purpose: as the interface for
// anything that only needs to read bytes, and as itself for the scan service,
// which has to ask whether the root is mounted at all — a question about this
// particular backing store, not about file stores in general.
builder.Services.AddSingleton(sp => new FileSystemAudioFileStore(
    sp.GetRequiredService<IOptions<FonotecaOptions>>().Value.LibraryPath));
builder.Services.AddSingleton<IAudioFileStore>(
    sp => sp.GetRequiredService<FileSystemAudioFileStore>());

builder.Services.AddSingleton<LibraryScanner>();
builder.Services.AddSingleton<LibraryScanService>();

// ---------------------------------------------------------------------------
// Identification: fingerprint, look up, tag.
// ---------------------------------------------------------------------------

// fpcalc takes a path and opens the file itself, so the fingerprinter needs the
// store rather than a stream (ADR 0001). Plain constructor values rather than
// IOptions, because Fonoteca.Ingest carries no NuGet references and keeping it
// that way is worth a lambda here.
builder.Services.AddSingleton<IAudioFingerprinter>(sp => new FpcalcFingerprinter(
    sp.GetRequiredService<FileSystemAudioFileStore>(),
    sp.GetRequiredService<IOptions<FonotecaOptions>>().Value.FpcalcPath));

// The third tool, and the only thing here qualified to measure audio: a tag
// library asked about a VBR MP3 answers with the first frame's bitrate, and
// asked about a truncated FLAC answers off an intact header. See IAudioProbe.
builder.Services.AddSingleton<IAudioProbe>(sp => new FfprobeAudioProbe(
    sp.GetRequiredService<FileSystemAudioFileStore>(),
    sp.GetRequiredService<IOptions<FonotecaOptions>>().Value.FfprobePath));

// The second decode, through ffmpeg's analysis filters: loudness, dynamic
// range, the bits really used, silence. Its own pass — see AnalysisService.
builder.Services.AddSingleton<IAudioMeasurer>(sp => new FfmpegAudioMeasurer(
    sp.GetRequiredService<FileSystemAudioFileStore>(),
    sp.GetRequiredService<IOptions<FonotecaOptions>>().Value.FfmpegPath));

// Tempo and key, in the same pass, where Essentia is configured.
builder.Services.AddSingleton<ITempoAndKeyMeasurer>(sp => new EssentiaTempoAndKeyMeasurer(
    sp.GetRequiredService<FileSystemAudioFileStore>(),
    sp.GetRequiredService<IOptions<FonotecaOptions>>().Value.EssentiaPythonPath is { Length: > 0 } python ? python : "python3"));

// A neural embedding of each song, in the same pass, where the model is configured.
builder.Services.AddSingleton<IEmbeddingMeasurer>(sp =>
{
    var settings = sp.GetRequiredService<IOptions<FonotecaOptions>>().Value;

    return new EssentiaEmbeddingMeasurer(
        sp.GetRequiredService<FileSystemAudioFileStore>(),
        settings.EssentiaPythonPath is { Length: > 0 } python ? python : "python3",
        settings.EmbeddingModelPath);
});

// The audio packets' hash, which tells a file another program retagged from one
// it replaced. Filled by the probe, compared by the scan.
builder.Services.AddSingleton(sp => new FfmpegAudioHasher(
    sp.GetRequiredService<FileSystemAudioFileStore>(),
    sp.GetRequiredService<IOptions<FonotecaOptions>>().Value.FfmpegPath));

// Subsonic's stream in a smaller format, encoded as it is sent.
builder.Services.AddSingleton(sp => new FfmpegTranscoder(
    sp.GetRequiredService<FileSystemAudioFileStore>(),
    sp.GetRequiredService<IOptions<FonotecaOptions>>().Value.FfmpegPath));

// getCoverArt's size: each cover scaled once and kept, named by its bytes. In
// the temp folder, since a cleared one only costs scaling again.
builder.Services.AddSingleton(sp =>
{
    var options = sp.GetRequiredService<IOptions<FonotecaOptions>>().Value;

    return new FfmpegCoverScaler(
        options.FfmpegPath,
        options.FfprobePath,
        Path.Combine(Path.GetTempPath(), "fonoteca-covers"));
});

// A booklet's pages as JPEGs, drawn once and kept in the temp folder like the covers.
builder.Services.AddSingleton(sp =>
{
    var options = sp.GetRequiredService<IOptions<FonotecaOptions>>().Value;

    return new PdfPageRenderer(
        options.PdftoppmPath,
        options.PdfinfoPath,
        Path.Combine(Path.GetTempPath(), "fonoteca-booklet-pages"));
});

builder.Services.AddSingleton<TagReader>();

// The read that answers "what is this file", as opposed to the read that
// authorises a write. Separate from TagReader because its contract is the
// opposite one: it never throws, it truncates, and nothing is decided from it —
// it is what the manual matching screen puts in front of a person.
builder.Services.AddSingleton<AudioFileDescriber>();
builder.Services.AddMemoryCache();

// The one switch that decides whether this process may modify a file at all.
// It is read here, once, so Fonoteca.Tagging never learns what FonotecaOptions
// is — and so there is exactly one place to look for the answer.
builder.Services.AddSingleton(new TagWriterOptions
{
    AllowFileMutation = fonoteca.AllowFileMutation,
});

builder.Services.AddScoped<IEventLog, EventLog>();
builder.Services.AddScoped<AcoustIdTagWriter>();

// The same verified write path, told what to write rather than knowing. Scoped
// beside the one above because both need a request's IEventLog.
builder.Services.AddScoped<TagWriter>();

// One at a time across the whole library: a scan clears the very columns an
// identification pass is filling in, so the two must not overlap.
builder.Services.AddSingleton<LibraryWorkGate>();
builder.Services.AddSingleton<IdentificationService>();
builder.Services.AddSingleton<EnrichmentService>();
builder.Services.AddSingleton<TagAlbumFiling>();
builder.Services.AddSingleton<ReleaseAttributionService>();
builder.Services.AddSingleton<ProbeService>();
builder.Services.AddSingleton<AnalysisService>();

// The one pass that rewrites audio files, and the only one nothing may start on
// its own — see TagWriteService. It is here because it is a pass; it is reached
// only from a button because of what it does.
builder.Services.AddSingleton<TagWriteService>();
builder.Services.AddSingleton<LibraryFlowService>();
builder.Services.AddScoped<AlbumReplacementService>();
builder.Services.AddScoped<DownloadFiling>();
builder.Services.AddScoped<Acquiring>();
builder.Services.AddSingleton<MusicBrainzCatchUp>();
builder.Services.AddHostedService<ProviderCatchUpService>();
builder.Services.AddScoped<FileManagerService>();

// Registered as a hosted service as well as a singleton, so shutdown cancels a
// running pass and waits for it rather than severing it mid-write.
builder.Services.AddHostedService(sp => sp.GetRequiredService<IdentificationService>());
builder.Services.AddHostedService(sp => sp.GetRequiredService<EnrichmentService>());
builder.Services.AddHostedService(sp => sp.GetRequiredService<ReleaseAttributionService>());
builder.Services.AddHostedService(sp => sp.GetRequiredService<ProbeService>());
builder.Services.AddHostedService(sp => sp.GetRequiredService<AnalysisService>());
builder.Services.AddHostedService(sp => sp.GetRequiredService<TagWriteService>());

// The worklist's answers, built before somebody clicks rather than while they
// wait. Hosted only — nothing else holds a reference to it.
builder.Services.AddHostedService<CandidateWarmService>();

// Every write to the Playlists folder, and the smart playlists' refresh on
// each release of the gate.
builder.Services.AddSingleton<PlaylistFiles>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<PlaylistFiles>());

// ---------------------------------------------------------------------------
// External services. Both are registered unconditionally, including when the
// key or the contact is missing: the failure then names the setting at the
// point of use, which is far more useful than a resolution error saying
// IAcoustIdLookup is not registered.
// ---------------------------------------------------------------------------

builder.Services.AddAcoustId(options =>
{
    options.ApiKey = fonoteca.AcoustIdApiKey;
    options.UserKey = fonoteca.AcoustIdUserKey;
});

builder.Services.AddMusicBrainz(options =>
{
    options.Server = new Uri(fonoteca.MusicBrainzServer);
    options.Contact = fonoteca.MusicBrainzContact;
    options.MinimumRequestInterval =
        TimeSpan.FromMilliseconds(fonoteca.MusicBrainzRequestIntervalMs);

    // The real version, so a request MusicBrainz has to ask about can be traced
    // to a build. An honest User-Agent is the whole basis of their rate policy.
    options.ApplicationVersion = ThisAssembly.Version;
});

builder.Services.AddCoverArtArchive(options =>
{
    options.Contact = fonoteca.MusicBrainzContact;
});

// Pictures of artists, which no other provider here has. The contact is
// MusicBrainz's, not a second setting: Wikimedia's user-agent policy asks the
// same question, and making an operator answer it twice is how one of the two
// ends up blank.
builder.Services.AddWikidata(options =>
{
    options.Contact = fonoteca.MusicBrainzContact;
});

// A third picture of artists, and the one that is looked up by MusicBrainz id
// rather than searched by name — so it is the only source that can reach an
// artist whose name is not spelled in Latin script. It needs no credential
// (they ship a public test key), so it works on a fresh install, which is what
// lets it sit in the chain rather than behind a flag.
builder.Services.AddAudioDbPortraits(options =>
{
    var audioDb = fonoteca.Providers.AudioDb;

    // Empty means "use their published test key", which is the default on the
    // options class. Assigning the empty string over it would turn a blank line
    // in a .env file into a source that refuses every lookup.
    if (!string.IsNullOrWhiteSpace(audioDb.ApiKey)) options.ApiKey = audioDb.ApiKey;
});

// Album motion artwork, from Apple Music's public pages. Like TheAudioDB it
// needs no credential, so it works on a fresh install; the contact is
// MusicBrainz's for the reason Wikidata's is. ADR 0014.
builder.Services.AddAppleMusic(options =>
{
    options.Contact = fonoteca.MusicBrainzContact;
    options.FallbackStorefront = fonoteca.AppleMusicFallbackStorefront;
});

// Lyrics, from LRCLIB, read by an enrichment stage and written into the files
// by the tag write. No credential; the contact is MusicBrainz's. ADR 0016.
builder.Services.AddLrclib(options => options.Contact = fonoteca.MusicBrainzContact);

// Listeners' plays, sent on to ListenBrainz with each account's own token and
// counted from its listens once (client issue #67). The contact is
// MusicBrainz's, the other MetaBrainz service's.
builder.Services.AddListenBrainz(options => options.Contact = fonoteca.MusicBrainzContact);
builder.Services.AddSingleton<NowPlayingBoard>();
builder.Services.AddSingleton<ListenBrainzService>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<ListenBrainzService>());

// The Qobuz catalogue the API itself reads: covers, discovery, shop genres. Signing
// and downloading live in the Qobuz provider service (ADR 0023).
builder.Services.AddQobuz(options =>
{
    var qobuz = fonoteca.Providers.Qobuz;

    options.AppId = qobuz.AppId;
    options.UserAuthToken = qobuz.UserAuthToken;

    // Clamped here rather than annotated on the options class: these settings
    // are nested, and ValidateDataAnnotations does not recurse into complex
    // properties — so a [Range] on them never runs. A negative value would
    // otherwise reach RequestGate's own guard and throw at first resolve,
    // which is a stack trace where a slow default belongs.
    options.MinimumRequestInterval =
        TimeSpan.FromMilliseconds(Math.Clamp(qobuz.MinRequestIntervalMs, 0, 60_000));
});

// An album's booklets: the archive's scanned pages and Qobuz's PDF, read by an
// enrichment stage. After both of the clients it asks.
builder.Services.AddAlbumBooklets();

// A shop's genre for an album MusicBrainz has none for, Apple Music's and else
// Qobuz's: the shop genre enrichment stage. After both of the clients it asks.
builder.Services.AddAlbumGenres();

// Singleton, because the one-at-a-time semaphore in it has to be one semaphore.
builder.Services.AddDownloadProviders(fonoteca.Acquisition);
builder.Services.AddSingleton<AlbumFetch>();
builder.Services.AddScoped<AlbumImport>();
builder.Services.AddScoped<AcquisitionService>();

// A singleton and a hosted service, so a request can wake it and shutdown can
// stop it between jobs.
builder.Services.AddSingleton<DownloadWorker>();

// ---------------------------------------------------------------------------
// Web
// ---------------------------------------------------------------------------

// A [Flags] enum is a bare string to the document; a role on the wire is one
// role, so the generated client gets their names.
builder.Services.AddOpenApi(openApi => openApi.AddSchemaTransformer((schema, context, _) =>
{
    if (context.JsonTypeInfo.Type == typeof(AccountRoles))
    {
        schema.Enum = [.. AccountEndpoints.Each((AccountRoles)~0).Select(role => (JsonNode)role.ToString())];
    }

    return Task.CompletedTask;
}));
builder.Services.AddSignalR();

// Accounts (ADR 0018): ASP.NET Core Identity, its cookie the web client's
// session. Every route needs a signed-in account unless it says otherwise —
// /health, the sign-in endpoints, and /rest and /mcp, which have guards of
// their own — and a route that changes the library one of OpenSubsonic's
// roles (AccountRoles), a column on the account rather than Identity's role
// tables, which AccountClaims turns into role claims.
//
// The application name fixes the Data Protection key ring's discriminator,
// which by default is the content root's path: without it, moving the
// checkout would leave every Subsonic password unreadable and every session
// cookie void.
builder.Services.AddDataProtection().SetApplicationName("Fonoteca");

// A password is long and nothing else, the owner's choice: no digit, case or
// symbol rules.
builder.Services
    .AddIdentityCore<Account>(identity =>
    {
        identity.Password.RequiredLength = 16;
        identity.Password.RequireDigit = false;
        identity.Password.RequireLowercase = false;
        identity.Password.RequireUppercase = false;
        identity.Password.RequireNonAlphanumeric = false;
    })
    .AddEntityFrameworkStores<FonotecaDbContext>()
    .AddSignInManager()
    .AddDefaultTokenProviders()
    .AddClaimsPrincipalFactory<AccountClaims>();

builder.Services
    .AddAuthentication(IdentityConstants.ApplicationScheme)
    .AddIdentityCookies();

// A client asking for data it may not have gets a status, never a redirect to
// a login page this API does not serve.
builder.Services.ConfigureApplicationCookie(cookie =>
{
    cookie.Cookie.Name = "fonoteca";
    cookie.Events.OnRedirectToLogin = context =>
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return Task.CompletedTask;
    };
    cookie.Events.OnRedirectToAccessDenied = context =>
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return Task.CompletedTask;
    };
});

// A reset password or a removed account ends that account's sessions in
// other browsers at their next request after a minute, not Identity's default
// thirty: the check is a primary-key read, once a minute per browser.
builder.Services.Configure<SecurityStampValidatorOptions>(
    stamp => stamp.ValidationInterval = TimeSpan.FromMinutes(1));

builder.Services.AddAuthorizationBuilder()
    .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

// The agent endpoint. Registered whether or not Fonoteca:McpToken is set and
// refused per request without one — see LibraryTools.Guard. Stateless: every
// tool is one call into a handler the web client already reaches, and nothing
// here asks the client anything back.
builder.Services
    .AddMcpServer()
    .WithHttpTransport(options => options.SessionMode = HttpServerSessionMode.Stateless)
    .WithTools<LibraryTools>();

// Numbers are numbers.
//
// ASP.NET's web JSON defaults set NumberHandling to AllowReadingFromString, and
// .NET 10's OpenAPI generator reports that honestly: every int in the document
// comes out as `["integer", "string"]`, so the generated TypeScript types every
// numeric field as `string | number`. Arithmetic on a count then fails to
// compile, and the workaround everyone reaches for — hand-declaring the
// response shape in the component — quietly abandons the generated contract
// that the OpenAPI seam exists to enforce.
//
// Strict costs nothing here: no endpoint accepts a JSON request body, and the
// responses were always going to be written as numbers. SignalR is unaffected;
// it carries its own protocol options.
builder.Services.ConfigureHttpJsonOptions(json =>
    json.SerializerOptions.NumberHandling = JsonNumberHandling.Strict);

// Migrations and configuration checks. In a hosted service rather than inline
// after Build(), because tools that construct the host without running it —
// the build-time OpenAPI generator, `dotnet ef` — would otherwise execute them
// as a side effect of `dotnet build`. See StartupTasks.
builder.Services.AddHostedService<StartupTasks>();

// After StartupTasks: its first round reads DownloadJobs, which the migration it runs creates.
builder.Services.AddHostedService(sp => sp.GetRequiredService<DownloadWorker>());
builder.Services.AddHostedService<HeartbeatService>();

builder.Services
    .AddHealthChecks()
    .AddDbContextCheck<FonotecaDbContext>(
        name: "database",
        failureStatus: HealthStatus.Unhealthy,
        tags: ["ready"]);

const string CorsPolicy = "fonoteca-web";
builder.Services.AddCors(options => options.AddPolicy(CorsPolicy, policy =>
{
    var origins = builder.Configuration
        .GetSection($"{FonotecaOptions.SectionName}:CorsOrigins")
        .Get<string[]>() ?? [];

    policy.WithOrigins(origins)
        .AllowAnyHeader()
        .AllowAnyMethod()
        // Required for SignalR: the negotiate handshake sends credentials.
        .AllowCredentials();
}));

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous();
}

// Authentication before the Subsonic guard, so the account the guard signs in
// is the one a request acts as, whatever cookie the browser also sent.
app.UseCors(CorsPolicy);
app.UseAuthentication();
app.Use(LibraryTools.Guard);
app.Use(SubsonicEndpoints.Guard);
app.UseAuthorization();

app.MapHealthChecks("/health").AllowAnonymous();
app.MapAccountEndpoints();
app.MapSystemEndpoints();
app.MapLibraryEndpoints();
app.MapFileEndpoints();
app.MapCatalogueEndpoints();
app.MapAcquireEndpoints();
app.MapHub<JobsHub>(JobsHub.Route);

// Not part of the contract packages/api-client is generated from. Its bearer
// token is its guard, not an account.
app.MapMcp(LibraryTools.Route).ExcludeFromDescription().AllowAnonymous();

// Neither is this one: OpenSubsonic is somebody else's contract, and a client
// generated from it would be a TypeScript wrapper around an API nothing in this
// workspace calls. Signed in by its own guard, with an account's name and
// password or an API key — see SubsonicEndpoints.Guard.
app.MapSubsonicEndpoints();

await app.RunAsync().ConfigureAwait(false);

/// <summary>Exposed so the integration tests can drive the real host with WebApplicationFactory.</summary>
public partial class Program;
