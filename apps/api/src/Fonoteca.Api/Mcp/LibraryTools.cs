using System.ComponentModel;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Fonoteca.Api.Acquisition;
using Fonoteca.Api.Configuration;
using Fonoteca.Api.Endpoints;
using Fonoteca.Api.Library;
using Fonoteca.Data;
using Fonoteca.Domain.Abstractions;
using Fonoteca.Domain.Catalogue;
using Fonoteca.Domain.Events;
using Fonoteca.Providers.MusicBrainz;
using Fonoteca.Providers.Qobuz;
using Fonoteca.Tagging;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace Fonoteca.Api.Mcp;

/// <summary>
/// The library as tools an agent calls over <c>/mcp</c>.
/// </summary>
/// <remarks>
/// <b>Every tool is a handler the web client already reaches, called directly.</b>
/// Not a copy of its rules and not a loopback request: the validation, the gate,
/// the 404s and the wording of every refusal are the endpoint's own, a problem
/// document comes back as the tool's error, and the answer is serialised with the
/// HTTP JSON options — so an agent reads exactly what the browser reads.
///
/// <b>Decisions go under <see cref="AgentCallerContext"/>, never the owner's.</b>
/// The owner approves a tool call; nobody listens to the file. The decision
/// endpoints write the agent twin of each by-a-person outcome for that caller and
/// the event log records the actor, so the catalogue can tell the two apart.
///
/// <b>What is deliberately missing.</b> Trash, move and upload, which act on
/// the disk. Qobuz is here too (search, album, whole-album and single-track
/// download, the owner's choice, 2026-11-21). The tag write and the flow that ends in it are here
/// (ADR 0021, the owner's choice), still behind
/// <c>Fonoteca:AllowFileMutation</c>, journalled as the agent and undone with
/// <c>undo_folder_edit</c>. <c>decide_recording</c> writes one AcoustID into
/// one file under the same flag, as the button on the same question does.
///
/// <b>Instance methods, so the SDK builds one per call from that request's
/// services.</b> A decision's database context and the event log it journals into
/// have to be the same scoped pair, or the journal entry is never saved.
///
/// Lists default to 50 rather than the endpoints' own defaults, which are sized
/// for a browser: a response here lands in a model's context.
/// </remarks>
[McpServerToolType]
public sealed class LibraryTools(IServiceProvider services, IOptions<JsonOptions> json)
{
    internal const string Route = "/mcp";

    private static readonly AgentCallerContext Agent = new();

    private static readonly string[] Startable = ["scan", "identify", "enrich", "probe", "analyse", "attribute"];

    private static readonly string[] Cancellable = ["identify", "enrich", "probe", "analyse", "attribute", "tags", "flow"];

    private static readonly string[] TagScopes = ["library", "album", "artist"];

    /// <summary>
    /// The token check, as middleware in front of <see cref="Route"/>.
    /// </summary>
    /// <remarks>
    /// Middleware, so it runs before anything the SDK maps under the route
    /// whatever shape those endpoints take. Read from options on every request:
    /// without a token the endpoint does not exist, and a client sending an empty
    /// bearer is not let in by an empty setting. Constant-time over the whole
    /// header, which leaks its length and nothing else.
    /// </remarks>
    internal static Task Guard(HttpContext context, RequestDelegate next)
    {
        if (!context.Request.Path.StartsWithSegments(Route)) return next(context);

        var token = context.RequestServices.GetRequiredService<IOptions<FonotecaOptions>>().Value.McpToken;

        if (string.IsNullOrWhiteSpace(token))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return Task.CompletedTask;
        }

        var sent = Encoding.UTF8.GetBytes(context.Request.Headers.Authorization.ToString());
        var expected = Encoding.UTF8.GetBytes($"Bearer {token}");

        if (!CryptographicOperations.FixedTimeEquals(sent, expected))
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        }

        return next(context);
    }

    [McpServerTool(Name = "library_status", ReadOnly = true)]
    [Description(
        "Whether each pass is running, how far it has got, what is pending and how its last run went: "
        + "scan, identify, enrich, probe, analyse, attribute, the tag write, and the flow that chains them.")]
    public async Task<string> LibraryStatus(CancellationToken cancellationToken = default) =>
        Json(new
        {
            Scan = LibraryEndpoints.GetLibraryScanStatus(Get<LibraryScanService>()).Value,
            Identify = (await LibraryEndpoints
                .GetIdentificationStatus(Get<IdentificationService>(), cancellationToken)
                .ConfigureAwait(false)).Value,
            Enrich = (await LibraryEndpoints
                .GetEnrichmentStatus(Get<EnrichmentService>(), cancellationToken)
                .ConfigureAwait(false)).Value,
            Probe = (await LibraryEndpoints
                .GetProbeStatus(Get<ProbeService>(), cancellationToken)
                .ConfigureAwait(false)).Value,
            Analyse = (await LibraryEndpoints
                .GetAnalysisStatus(Get<AnalysisService>(), cancellationToken)
                .ConfigureAwait(false)).Value,
            Attribute = (await LibraryEndpoints
                .GetAttributionStatus(Get<ReleaseAttributionService>(), cancellationToken)
                .ConfigureAwait(false)).Value,
            Tags = (await LibraryEndpoints
                .GetTagWriteStatus(Get<TagWriteService>(), cancellationToken)
                .ConfigureAwait(false)).Value,
            Flow = LibraryEndpoints.GetFlowStatus(Get<LibraryFlowService>()).Value,
        });

    [McpServerTool(Name = "musicbrainz_health", ReadOnly = true)]
    [Description("Which MusicBrainz server is configured and whether it is answering. Cached for 30 seconds.")]
    public async Task<string> MusicBrainzHealth(CancellationToken cancellationToken = default) =>
        Json(await SystemEndpoints
            .GetMusicBrainzHealth(Get<MusicBrainzHealthProbe>(), cancellationToken)
            .ConfigureAwait(false));

    [McpServerTool(Name = "open_questions", ReadOnly = true)]
    [Description(
        "What the passes refused to decide, as questions for a person, counted by reason. An item id "
        + "`recording:{guid}` is one media file: pass the guid to recording_candidates, get_file and "
        + "decide_recording. `release:{stamp}` is an album component: pass the stamp, as a string, to "
        + "component_candidates and decide_component. Questions nothing can recover candidates for "
        + "are answered by folder: folder_contents, search_releases, release_slots, file_under_release "
        + "or mark_folder_unreleased.")]
    public async Task<string> OpenQuestions(
        int skip = 0,
        int take = 50,
        CancellationToken cancellationToken = default) =>
        Answer(await CatalogueEndpoints
            .GetOpenQuestions(Get<FonotecaDbContext>(), cancellationToken, skip, take)
            .ConfigureAwait(false));

    [McpServerTool(Name = "list_artists", ReadOnly = true)]
    [Description(
        "Artists in the library, alphabetically. `query` matches anywhere in the name, "
        + "case-insensitively. `sort`: omit for alphabetical, `tracks` for most songs first, "
        + "`albums` for most albums first. `scope`: "
        + "omit for the artists albums are billed to, `all` for everyone credited — composers, "
        + "conductors, guests.")]
    public async Task<string> ListArtists(
        string? query = null,
        string? sort = null,
        string? scope = null,
        int skip = 0,
        int take = 50,
        CancellationToken cancellationToken = default) =>
        Answer(await CatalogueEndpoints
            .GetArtists(Get<FonotecaDbContext>(), cancellationToken, query, sort, scope, skip, take)
            .ConfigureAwait(false));

    [McpServerTool(Name = "get_artist", ReadOnly = true)]
    [Description("One artist, by catalogue id, and every track of theirs in the library.")]
    public async Task<string> GetArtist(Guid id, CancellationToken cancellationToken = default) =>
        Answer(await CatalogueEndpoints
            .GetArtist(id, Get<FonotecaDbContext>(), cancellationToken)
            .ConfigureAwait(false));

    [McpServerTool(Name = "list_albums", ReadOnly = true)]
    [Description(
        "Albums (release groups) the library holds at least one track of, with the weakest "
        + "certainty any of their files carries. `editionId` names the pressing only where every "
        + "file is filed under the same one, and only then is held set against track count. "
        + "`query` matches the title. `sort`: omit for title, `year` (newest first), `artist` or "
        + "`added`. `noRelease` lists the album folders answered as coming from no release, "
        + "unpaged and outside `total`.")]
    public async Task<string> ListAlbums(
        string? query = null,
        string? sort = null,
        int skip = 0,
        int take = 50,
        CancellationToken cancellationToken = default) =>
        Answer(await CatalogueEndpoints
            .GetAlbums(Get<FonotecaDbContext>(), cancellationToken, query, sort, skip, take)
            .ConfigureAwait(false));

    [McpServerTool(Name = "get_album", ReadOnly = true)]
    [Description(
        "One album, by catalogue id (the release group's): every stored edition's tracks at "
        + "once, each flagged held or not with the editions that print it, the files no edition "
        + "prints, and the album folders with the pressing each is filed under.")]
    public async Task<string> GetAlbum(Guid id, CancellationToken cancellationToken = default) =>
        Answer(await CatalogueEndpoints
            .GetAlbum(id, Get<FonotecaDbContext>(), cancellationToken)
            .ConfigureAwait(false));

    [McpServerTool(Name = "get_file", ReadOnly = true)]
    [Description(
        "One media file: path, size, measured length and each pass's outcome, plus — read from the "
        + "bytes now — codec, bitrate, sample rate, bit depth, channels and the file's own tags, "
        + "including any MusicBrainz ids a tagger left in it.")]
    public async Task<string> GetFile(Guid file, CancellationToken cancellationToken = default) =>
        Answer(await CatalogueEndpoints
            .GetSubjectFile(file, Get<FonotecaDbContext>(), Get<AudioFileDescriber>(), cancellationToken)
            .ConfigureAwait(false));

    [McpServerTool(Name = "list_folder", ReadOnly = true)]
    [Description(
        "One directory of the library as it is on disk, non-audio files included, with the "
        + "catalogue's counts on each entry. `path` is library-relative; omit it for the root.")]
    public async Task<string> ListFolder(string? path = null, CancellationToken cancellationToken = default) =>
        Answer(await FileEndpoints
            .ListFolder(Get<FileManagerService>(), cancellationToken, path)
            .ConfigureAwait(false));

    [McpServerTool(Name = "folder_contents", ReadOnly = true)]
    [Description(
        "Every catalogued file under one library-relative folder, in path order, with what each is "
        + "filed under and whether it is still an open question. The media file ids for "
        + "file_under_release come from here.")]
    public async Task<string> FolderContents(string folder, CancellationToken cancellationToken = default) =>
        Answer(await CatalogueEndpoints
            .GetFolderContents(folder, Get<FonotecaDbContext>(), cancellationToken)
            .ConfigureAwait(false));

    [McpServerTool(Name = "recording_candidates", ReadOnly = true)]
    [Description(
        "The recordings one file could be, re-asked from its stored fingerprint and answered from the "
        + "catalogue's cache when that is under a week old; a cold answer takes tens of seconds. Each "
        + "candidate carries its drift against the file, performers, releases and ISRCs. For "
        + "questions whose reason is Ambiguous or BelowThreshold.")]
    public async Task<string> RecordingCandidates(Guid file, CancellationToken cancellationToken = default) =>
        Answer(await CatalogueEndpoints
            .GetRecordingCandidates(
                file,
                Get<FonotecaDbContext>(),
                Get<IAcoustIdLookup>(),
                Get<IMusicBrainzCatalogue>(),
                Get<IClock>(),
                cancellationToken)
            .ConfigureAwait(false));

    [McpServerTool(Name = "component_candidates", ReadOnly = true)]
    [Description(
        "The albums one refused component could be, with how many of its files each explains and "
        + "how closely the lengths agree. `stamp` is the number in the question's `release:{stamp}` "
        + "id, as a string. For questions whose reason is NoConfidentFit.")]
    public async Task<string> ComponentCandidates(string stamp, CancellationToken cancellationToken = default) =>
        Answer(await CatalogueEndpoints
            .GetComponentCandidates(
                stamp,
                Get<FonotecaDbContext>(),
                Get<IMusicBrainzCatalogue>(),
                Get<IOptions<FonotecaOptions>>(),
                Get<IClock>(),
                cancellationToken)
            .ConfigureAwait(false));

    [McpServerTool(Name = "search_releases", ReadOnly = true)]
    [Description(
        "Free-text MusicBrainz release search, in MusicBrainz query syntax (`artist:`, `date:`). A "
        + "release MBID or URL is looked up directly instead. Search fails against a self-hosted "
        + "mirror, which has no search index; a pasted MBID still works there.")]
    public async Task<string> SearchReleases(
        string q,
        int take = 10,
        CancellationToken cancellationToken = default) =>
        Answer(await CatalogueEndpoints
            .SearchReleases(Get<IMusicBrainzCatalogue>(), cancellationToken, q, take)
            .ConfigureAwait(false));

    [McpServerTool(Name = "release_slots", ReadOnly = true)]
    [Description(
        "Every position on one MusicBrainz release, by release MBID, with lengths in milliseconds. "
        + "Given a library-relative `folder`, positions already held by that folder's files filed "
        + "under this same release name them in `heldBy` — seat new files onto the gaps.")]
    public async Task<string> ReleaseSlots(
        Guid release,
        string? folder = null,
        CancellationToken cancellationToken = default) =>
        Answer(await CatalogueEndpoints
            .GetReleaseSlots(release, folder, Get<FonotecaDbContext>(), Get<IMusicBrainzCatalogue>(), cancellationToken)
            .ConfigureAwait(false));

    [McpServerTool(Name = "start_pass")]
    [Description(
        "Start a pass. `scan` walks the library and reconciles the catalogue, answers when done, and "
        + "starts identify after it when that is configured. `identify` fingerprints files with no "
        + "AcoustID and looks them up; it writes tags only with Fonoteca:AllowFileMutation on. `enrich` "
        + "fetches recordings, works and artists. `probe` decodes every file for quality and "
        + "integrity. `analyse` decodes every file again for loudness, dynamic range, real bit depth, "
        + "silence and clipping. `attribute` decides each album folder's release. One runs at a time and the "
        + "rest answer busy; poll library_status.")]
    public async Task<string> StartPass(
        [Description("scan, identify, enrich, probe, analyse or attribute")] string kind,
        CancellationToken cancellationToken = default) =>
        Answer(kind switch
        {
            "scan" => (IResult)await LibraryEndpoints
                .ScanLibrary(
                    Get<LibraryScanService>(),
                    Get<IdentificationService>(),
                    Get<IOptions<FonotecaOptions>>(),
                    cancellationToken)
                .ConfigureAwait(false),
            "identify" => await LibraryEndpoints
                .StartIdentification(Get<IdentificationService>(), cancellationToken)
                .ConfigureAwait(false),
            "enrich" => await LibraryEndpoints
                .StartEnrichment(Get<EnrichmentService>(), cancellationToken)
                .ConfigureAwait(false),
            "probe" => await LibraryEndpoints
                .StartProbe(Get<ProbeService>(), cancellationToken)
                .ConfigureAwait(false),
            "analyse" => await LibraryEndpoints
                .StartAnalysis(Get<AnalysisService>(), cancellationToken)
                .ConfigureAwait(false),
            "attribute" => await LibraryEndpoints
                .StartAttribution(Get<ReleaseAttributionService>(), cancellationToken)
                .ConfigureAwait(false),
            _ => throw Unknown(kind, Startable),
        });

    [McpServerTool(Name = "cancel_pass")]
    [Description("Ask a running pass to stop after the item it is on. A scan cannot be cancelled.")]
    public string CancelPass([Description("identify, enrich, probe, analyse, attribute, tags or flow")] string kind) =>
        Answer(kind switch
        {
            "identify" => (IResult)LibraryEndpoints.CancelIdentification(Get<IdentificationService>()),
            "enrich" => LibraryEndpoints.CancelEnrichment(Get<EnrichmentService>()),
            "probe" => LibraryEndpoints.CancelProbe(Get<ProbeService>()),
            "analyse" => LibraryEndpoints.CancelAnalysis(Get<AnalysisService>()),
            "attribute" => LibraryEndpoints.CancelAttribution(Get<ReleaseAttributionService>()),
            "tags" => LibraryEndpoints.CancelTagWrite(Get<TagWriteService>()),
            "flow" => LibraryEndpoints.CancelFlow(Get<LibraryFlowService>()),
            _ => throw Unknown(kind, Cancellable),
        });

    [McpServerTool(Name = "start_flow")]
    [Description(
        "Run the whole chain on the server: scan, identify, enrich, attribute, probe, analyse and then "
        + "the tag write over the library, each when the one before has finished. The first step that "
        + "cannot start or records an error ends it and is named in library_status under `flow`. "
        + "`writeTags` false stops after analyse and leaves the files alone. With file writing off the "
        + "tag write is a dry run. Refused where a flow is already running.")]
    public string StartFlow(bool writeTags = true) =>
        Answer(LibraryEndpoints.StartFlow(Get<LibraryFlowService>(), Agent, writeTags));

    [McpServerTool(Name = "write_tags")]
    [Description(
        "Write what the catalogue knows into the files: the whole library, one album (`id` is its "
        + "release group) or one artist. Journalled as the agent and undone per folder with "
        + "undo_folder_edit. One runs at a time; poll library_status. Does nothing to the disk while "
        + "file writing is off, and the answer says so.")]
    public async Task<string> WriteTags(
        [Description("library, album or artist")] string scope,
        [Description("The album's or artist's id; omitted for the library")] Guid? id = null,
        CancellationToken cancellationToken = default)
    {
        if (scope != "library" && id is null) throw new McpException($"`id` is required for scope `{scope}`.");

        return Answer(scope switch
        {
            "library" => (IResult)await CatalogueEndpoints
                .StartAsync(Get<TagWriteService>(), TagWriteScope.Library, Agent, cancellationToken)
                .ConfigureAwait(false),
            "album" => await CatalogueEndpoints
                .WriteAlbumTags(id!.Value, Get<FonotecaDbContext>(), Get<TagWriteService>(), Agent, cancellationToken)
                .ConfigureAwait(false),
            "artist" => await CatalogueEndpoints
                .WriteArtistTags(id!.Value, Get<FonotecaDbContext>(), Get<TagWriteService>(), Agent, cancellationToken)
                .ConfigureAwait(false),
            _ => throw Unknown(scope, TagScopes),
        });
    }

    [McpServerTool(Name = "list_playlists", ReadOnly = true)]
    [Description("Every playlist, static and smart, with its id, name, song count and first albums.")]
    public async Task<string> ListPlaylists(CancellationToken cancellationToken = default) =>
        Json((await CatalogueEndpoints
            .GetPlaylists(Get<FonotecaDbContext>(), Get<PlaylistFiles>(), cancellationToken)
            .ConfigureAwait(false)).Value);

    [McpServerTool(Name = "get_playlist", ReadOnly = true)]
    [Description(
        "One playlist's entries in order, with the `version` update_playlist needs. `id` is a static "
        + "playlist's file name, or a smart playlist's guid.")]
    public async Task<string> GetPlaylist(string id, CancellationToken cancellationToken = default) =>
        Answer(Guid.TryParse(id, out var smart)
            ? await CatalogueEndpoints
                .GetSmartPlaylist(smart, Get<FonotecaDbContext>(), Get<PlaylistFiles>(), cancellationToken)
                .ConfigureAwait(false)
            : await CatalogueEndpoints
                .GetPlaylist(id, Get<FonotecaDbContext>(), Get<PlaylistFiles>(), cancellationToken)
                .ConfigureAwait(false));

    [McpServerTool(Name = "create_playlist")]
    [Description(
        "A new static playlist as `Playlists/<name>.m3u8`, optionally with songs. `recordingIds` are "
        + "songs (each written as its best copy), `fileIds` are files, written after the songs.")]
    public async Task<string> CreatePlaylist(
        string name,
        Guid[]? recordingIds = null,
        Guid[]? fileIds = null,
        CancellationToken cancellationToken = default) =>
        Answer(await CatalogueEndpoints
            .CreatePlaylist(
                new CreatePlaylistRequest(name, recordingIds, fileIds),
                Get<FonotecaDbContext>(),
                Get<PlaylistFiles>(),
                cancellationToken)
            .ConfigureAwait(false));

    [McpServerTool(Name = "add_playlist_songs")]
    [Description("Add songs (`recordingIds`) or files (`fileIds`) to the end of a static playlist.")]
    public async Task<string> AddPlaylistSongs(
        string id,
        Guid[]? recordingIds = null,
        Guid[]? fileIds = null,
        CancellationToken cancellationToken = default) =>
        Answer(await CatalogueEndpoints
            .AddPlaylistSongs(
                id,
                new AddPlaylistSongsRequest(recordingIds, fileIds),
                Get<FonotecaDbContext>(),
                Get<PlaylistFiles>(),
                cancellationToken)
            .ConfigureAwait(false));

    [McpServerTool(Name = "update_playlist")]
    [Description(
        "Rename a static playlist, and/or set the order of its entries: `entries` is the new order as "
        + "indexes into get_playlist's entries, an index left out is removed, and it needs the `version` "
        + "get_playlist returned. Refused when the file has changed since.")]
    public async Task<string> UpdatePlaylist(
        string id,
        string? name = null,
        int[]? entries = null,
        string? version = null,
        CancellationToken cancellationToken = default) =>
        Answer(await CatalogueEndpoints
            .UpdatePlaylist(
                id,
                new UpdatePlaylistRequest(name, entries, version),
                Get<FonotecaDbContext>(),
                Get<PlaylistFiles>(),
                cancellationToken)
            .ConfigureAwait(false));

    [McpServerTool(Name = "delete_playlist", Destructive = true)]
    [Description("Delete a playlist, static or smart (by its guid): its file moves to the trash.")]
    public async Task<string> DeletePlaylist(string id, CancellationToken cancellationToken = default) =>
        Answer(Guid.TryParse(id, out var smart)
            ? await CatalogueEndpoints
                .DeleteSmartPlaylist(
                    smart,
                    Get<FonotecaDbContext>(),
                    Get<PlaylistFiles>(),
                    Get<IOptions<FonotecaOptions>>(),
                    Get<IClock>(),
                    Get<ILogger<PlaylistFiles>>(),
                    cancellationToken)
                .ConfigureAwait(false)
            : await CatalogueEndpoints
                .DeletePlaylist(
                    id,
                    Get<FonotecaDbContext>(),
                    Get<PlaylistFiles>(),
                    Get<IOptions<FonotecaOptions>>(),
                    Get<IClock>(),
                    Get<ILogger<PlaylistFiles>>(),
                    cancellationToken)
                .ConfigureAwait(false));

    [McpServerTool(Name = "preview_smart_playlist", ReadOnly = true)]
    [Description(
        "What smart-playlist rules would hold, saving nothing: the number of songs, their duration and the first 200. "
        + SmartCriteriaShape)]
    public async Task<string> PreviewSmartPlaylist(string criteria, CancellationToken cancellationToken = default) =>
        Answer(await CatalogueEndpoints
            .PreviewSmartPlaylist(
                new SmartPreviewRequest(CriteriaOf(criteria)),
                new ClaimsPrincipal(),
                Get<UserManager<Account>>(),
                Get<FonotecaDbContext>(),
                Get<IClock>(),
                cancellationToken)
            .ConfigureAwait(false));

    [McpServerTool(Name = "create_smart_playlist")]
    [Description(
        "A new smart playlist: rules the library keeps an m3u of, written again after every pass. It has "
        + "no owner, so rules about hearts, plays and tags match nothing. " + SmartCriteriaShape)]
    public async Task<string> CreateSmartPlaylist(
        string name,
        string criteria,
        CancellationToken cancellationToken = default) =>
        Answer(await CatalogueEndpoints
            .CreateSmartPlaylist(
                new SmartPlaylistRequest(name, CriteriaOf(criteria)),
                new ClaimsPrincipal(),
                Get<UserManager<Account>>(),
                Get<FonotecaDbContext>(),
                Get<PlaylistFiles>(),
                Get<IClock>(),
                cancellationToken)
            .ConfigureAwait(false));

    [McpServerTool(Name = "update_smart_playlist")]
    [Description("Rename a smart playlist or change its rules; omitted keeps the old. " + SmartCriteriaShape)]
    public async Task<string> UpdateSmartPlaylist(
        Guid id,
        string? name = null,
        string? criteria = null,
        CancellationToken cancellationToken = default) =>
        Answer(await CatalogueEndpoints
            .UpdateSmartPlaylist(
                id,
                new SmartPlaylistRequest(name, criteria is null ? null : CriteriaOf(criteria)),
                new ClaimsPrincipal(),
                Get<UserManager<Account>>(),
                Get<FonotecaDbContext>(),
                Get<PlaylistFiles>(),
                Get<IClock>(),
                cancellationToken)
            .ConfigureAwait(false));

    private const string SmartCriteriaShape =
        "`criteria` is JSON: {\"rules\": <rule>, \"sort\": \"Added\", \"reverse\": false, \"limit\": null, \"sortField\": null}. "
        + "A rule is a group {\"match\": \"All\"|\"Any\", \"rules\": [<rule>…]} or a condition "
        + "{\"field\": \"Genre\", \"operator\": \"Is\", \"value\": \"Jazz\", \"to\": null}. "
        + "Fields and operators are the names in the OpenAPI document (SmartField, SmartOperator).";

    private static SmartCriteria CriteriaOf(string criteria) =>
        SmartRules.Parse(criteria)
        ?? throw new McpException("`criteria` is not smart-playlist rules; see the tool description for the shape.");

    [McpServerTool(Name = "decide_recording")]
    [Description(
        "Answer one file's identification question. `answer` is `recording`, with the chosen MBID "
        + "from recording_candidates, or `none` — the audio is none of the candidates. Recorded as an "
        + "agent's decision, never the owner's, and it takes the file off the identification and "
        + "enrichment worklists for good. Choosing a recording writes its AcoustID into the file's "
        + "tags when Fonoteca:AllowFileMutation is on. Put the candidates and your reasoning in front "
        + "of the owner before calling this.")]
    public async Task<string> DecideRecording(
        [Description("The media file id: the guid in a `recording:{guid}` question.")] Guid file,
        [Description("`recording` or `none`.")] string answer,
        [Description("The MusicBrainz recording MBID. Required with `recording`, refused with `none`.")] Guid? recording = null,
        CancellationToken cancellationToken = default) =>
        Answer(await CatalogueEndpoints
            .DecideRecording(
                file,
                new RecordingDecisionRequest(answer, recording),
                Get<FonotecaDbContext>(),
                Get<IAcoustIdLookup>(),
                Get<IMusicBrainzCatalogue>(),
                Get<AcoustIdTagWriter>(),
                Get<IEventLog>(),
                Get<LibraryWorkGate>(),
                Agent,
                Get<IClock>(),
                cancellationToken)
            .ConfigureAwait(false));

    [McpServerTool(Name = "decide_component")]
    [Description(
        "Answer one album component's question. `answer` is `release`, with the MBID from "
        + "component_candidates, or `none` — these files came from none of the albums offered. Files "
        + "the chosen release does not list stay open. Catalogue only: no file is touched. Recorded "
        + "as an agent's decision. Put the candidates and your reasoning in front of the owner first.")]
    public async Task<string> DecideComponent(
        [Description("The number in a `release:{stamp}` question, as a string.")] string stamp,
        [Description("`release` or `none`.")] string answer,
        [Description("The MusicBrainz release MBID. Required with `release`, refused with `none`.")] Guid? release = null,
        CancellationToken cancellationToken = default) =>
        Answer(await CatalogueEndpoints
            .DecideComponent(
                stamp,
                new ComponentDecisionRequest(answer, release),
                Get<FonotecaDbContext>(),
                Get<IMusicBrainzCatalogue>(),
                Get<IEventLog>(),
                Get<LibraryWorkGate>(),
                Agent,
                Get<IClock>(),
                cancellationToken)
            .ConfigureAwait(false));

    [McpServerTool(Name = "file_under_release")]
    [Description(
        "File chosen files onto chosen positions of one MusicBrainz release, for files nothing could "
        + "identify. The seating is committed exactly as sent and nothing checks it, so compare each "
        + "file's length with release_slots first. Files that are no longer open questions are "
        + "skipped. Catalogue only; recorded as an agent's decision. Show the owner the pairing "
        + "before calling this.")]
    public async Task<string> FileUnderRelease(
        [Description("The MusicBrainz release MBID.")] Guid release,
        [Description("One entry per file: the media file id, and the disc and position it sits on.")] IReadOnlyList<AlbumFilingPair> pairs,
        CancellationToken cancellationToken = default) =>
        Answer(await CatalogueEndpoints
            .FileFilesUnderRelease(
                new AlbumFilingRequest(release, pairs),
                Get<FonotecaDbContext>(),
                Get<IMusicBrainzCatalogue>(),
                Get<IEventLog>(),
                Get<LibraryWorkGate>(),
                Agent,
                Get<IClock>(),
                cancellationToken)
            .ConfigureAwait(false));

    [McpServerTool(Name = "mark_folder_unreleased")]
    [Description(
        "Say a library-relative folder, and everything beneath it, is nobody's release — a mixtape, "
        + "a private recording — so its open questions close and no pass asks about them again. Only "
        + "the refused legs change. Undoing it is a hand-written UPDATE. Recorded as an agent's "
        + "decision.")]
    public async Task<string> MarkFolderUnreleased(string folder, CancellationToken cancellationToken = default) =>
        Answer(await CatalogueEndpoints
            .MarkFolderUnreleased(
                new FolderUnreleasedRequest(folder),
                Get<FonotecaDbContext>(),
                Get<IEventLog>(),
                Get<LibraryWorkGate>(),
                Agent,
                Get<IClock>(),
                cancellationToken)
            .ConfigureAwait(false));

    [McpServerTool(Name = "reopen_folder")]
    [Description(
        "Say the passes matched a library-relative folder wrongly: every placed file under it gives "
        + "up its recording, track and release and becomes one open question that no pass will "
        + "answer again. Recorded as an agent's decision.")]
    public async Task<string> ReopenFolder(string folder, CancellationToken cancellationToken = default) =>
        Answer(await CatalogueEndpoints
            .ReopenFolder(
                new FolderReopenRequest(folder),
                Get<FonotecaDbContext>(),
                Get<IEventLog>(),
                Get<LibraryWorkGate>(),
                Agent,
                Get<IClock>(),
                cancellationToken)
            .ConfigureAwait(false));

    [McpServerTool(Name = "folder_tags")]
    [Description(
        "The tags of an album folder's files as the editor shows them: per file and field, the value "
        + "the tag write would put in the file, the catalogue's, the file's own, and whether a person "
        + "or agent set it. Where the folder is one album, `album` holds its title, artist and year.")]
    public async Task<string> FolderTags(string folder, CancellationToken cancellationToken = default) =>
        Answer(await CatalogueEndpoints.GetFolderTags(folder, Get<TagWriteService>(), cancellationToken).ConfigureAwait(false));

    [McpServerTool(Name = "edit_tags")]
    [Description(
        "Set one tag on files of an album folder and write them at once, as the tag editor does. "
        + "`field` is one of TITLE, ARTIST, ALBUM, ALBUMARTIST, YEAR, TRACKNUMBER, TRACKTOTAL, "
        + "DISCNUMBER, DISCTOTAL, GENRE, COMPOSER, COMMENT. `value` null takes the field out of the "
        + "files; `reset` forgets the value set before. `files` are file names or paths in the folder, "
        + "or omitted for all of them — and for ALBUM, ALBUMARTIST and YEAR where the folder is one "
        + "album: the title and artist are corrected for the whole album, the year for every file of "
        + "the folder. Refused while file writing is off. "
        + "Recorded as an agent's; undo_folder_edit takes it back. Show the owner the change first.")]
    public async Task<string> EditTags(
        string folder,
        string field,
        string? value,
        [Description("File names or library-relative paths in the folder; omitted for every file.")] string[]? files = null,
        bool reset = false,
        CancellationToken cancellationToken = default)
    {
        var tags = Get<TagWriteService>();
        var state = await tags.FolderTagsAsync(folder.TrimEnd('/'), cancellationToken).ConfigureAwait(false);

        if (state is null) return Answer(await CatalogueEndpoints.GetFolderTags(folder, tags, cancellationToken).ConfigureAwait(false));

        List<TagEdit> changes = state.AlbumWide && files is null && Domain.Catalogue.PersonTags.AlbumFields.Contains(field)
            ? [new TagEdit(null, field, value, reset)]
            : [.. state.Files
                .Where(file => files is null || files.Any(name => file.Path == name || file.Path.EndsWith("/" + name, StringComparison.Ordinal)))
                .Select(file => new TagEdit(file.Id, field, value, reset))];

        return Answer(await CatalogueEndpoints
            .SaveFolderTags(new TagEditRequest(folder, changes), tags, Agent, cancellationToken)
            .ConfigureAwait(false));
    }

    [McpServerTool(Name = "set_album_genres")]
    [Description(
        "Say which genres an album (release group, by catalogue id as get_album takes it) is: each "
        + "a MusicBrainz genre or one of Fonoteca's tree, most important first, at most twelve. They "
        + "replace MusicBrainz's and the shops' genres, and no enrichment run replaces them; the files "
        + "get them at the next tag write. An empty list takes them back. Recorded as an agent's. "
        + "Show the owner the genres first.")]
    public async Task<string> SetAlbumGenres(
        Guid album,
        [Description("Genre names, most important first, e.g. [\"blues\", \"blues rock\"].")] string[] genres,
        CancellationToken cancellationToken = default) =>
        Answer(await CatalogueEndpoints
            .SetAlbumGenres(album, new AlbumGenresRequest(genres), Get<FonotecaDbContext>(), Agent, cancellationToken)
            .ConfigureAwait(false));

    [McpServerTool(Name = "set_recording_work")]
    [Description(
        "Say which MusicBrainz work a recording (by catalogue id, as get_album lists it) performs, where "
        + "MusicBrainz links none or the wrong one: the work's MusicBrainz id, the movement where the "
        + "recording is one. MusicBrainz is asked for the work, so the piece it is part of, its place there "
        + "and its composers come with it, and no enrichment run replaces it. Null takes the link back. "
        + "Recorded as an agent's. Show the owner the works first.")]
    public async Task<string> SetRecordingWork(
        Guid recording,
        [Description("The work's MusicBrainz id, or null to take the link back.")] Guid? work,
        CancellationToken cancellationToken = default) =>
        Answer(await CatalogueEndpoints
            .SetRecordingWork(
                recording,
                new RecordingWorkRequest(work),
                Get<FonotecaDbContext>(),
                Get<IMusicBrainzCatalogue>(),
                Agent,
                Get<IClock>(),
                cancellationToken)
            .ConfigureAwait(false));

    [McpServerTool(Name = "undo_folder_edit")]
    [Description(
        "Step one album folder back by one edit to its files, newest first: a tag write's tags, "
        + "renames, links and sleeve together, or identification's AcoustID. Undoing a tag write "
        + "also reopens the folder as a question. Call again to step further back. Refused while "
        + "file writing is off. Recorded as an agent's. Show the owner the folder before calling this.")]
    public async Task<string> UndoFolderEdit(string folder, CancellationToken cancellationToken = default) =>
        Answer(await CatalogueEndpoints
            .UndoFolder(new FolderUndoRequest(folder), Get<TagWriteService>(), Agent, cancellationToken)
            .ConfigureAwait(false));

    [McpServerTool(Name = "set_folder_album")]
    [Description(
        "Say which album (release group) an album folder is: every file in it is filed under the "
        + "album with no pressing claimed, whatever any pass or person decided before, and the next "
        + "attribution run may prove one of that album's editions but never another album. `folder` "
        + "is an album folder as get_album prints it; `release` is any release of the album, e.g. "
        + "from search_releases. Recorded as an agent's decision. Show the owner the album before "
        + "calling this.")]
    public async Task<string> SetFolderAlbum(
        string folder,
        [Description("Any MusicBrainz release MBID of the album.")] Guid release,
        CancellationToken cancellationToken = default) =>
        Answer(await CatalogueEndpoints
            .SetFolderAlbum(
                new FolderAlbumRequest(folder, release),
                Get<FonotecaDbContext>(),
                Get<IMusicBrainzCatalogue>(),
                Get<IEventLog>(),
                Get<LibraryWorkGate>(),
                Agent,
                Get<IClock>(),
                cancellationToken)
            .ConfigureAwait(false));

    [McpServerTool(Name = "list_download_providers", ReadOnly = true)]
    [Description("The configured download providers (for example qobuz, youtube, torrent) and what each says about itself: whether it is configured, whether it can download, and whether it describes albums.")]
    public async Task<string> ListDownloadProviders(CancellationToken cancellationToken = default) =>
        Answer(await AcquireEndpoints.ListProviders(Get<DownloadProviders>(), cancellationToken).ConfigureAwait(false));

    [McpServerTool(Name = "search_offered_albums", ReadOnly = true)]
    [Description("Search one download provider for albums. Returns the provider's album ids for the other download tools.")]
    public async Task<string> SearchOfferedAlbums(
        string provider,
        string query,
        int limit = 10,
        CancellationToken cancellationToken = default) =>
        Answer(await AcquireEndpoints
            .SearchAlbums(provider, query, Get<DownloadProviders>(), cancellationToken, limit)
            .ConfigureAwait(false));

    [McpServerTool(Name = "get_offered_album", ReadOnly = true)]
    [Description("One provider's album with its track list and each track's id.")]
    public async Task<string> GetOfferedAlbum(string provider, string albumId, CancellationToken cancellationToken = default) =>
        Answer(await AcquireEndpoints.GetAlbum(provider, albumId, Get<DownloadProviders>(), cancellationToken).ConfigureAwait(false));

    [McpServerTool(Name = "download_album")]
    [Description(
        "Ask a download provider for an album, spending whatever that provider costs the owner. The download runs "
        + "in the background: this answers with the download, whose progress list_downloads shows. Asking again "
        + "for an album already being fetched answers that download; an interrupted one resumes. An album "
        + "already held is replaced only where the provider's is better or has more tracks, and only with file "
        + "replacement on; then this answers the refusal instead. Show the owner the album before calling this.")]
    public async Task<string> DownloadAlbum(
        string provider,
        string albumId,
        [Description("The owner has said to replace the held folder though its files cannot be shown to be this album.")] bool confirmed = false,
        [Description("The owner has said this is not the album held, to be downloaded as one of its own.")] bool separate = false,
        CancellationToken cancellationToken = default) =>
        Answer(await AcquireEndpoints
            .DownloadAlbum(provider, albumId, confirmed, separate, Get<AcquisitionService>(), Get<ICallerContext>(), cancellationToken)
            .ConfigureAwait(false));

    [McpServerTool(Name = "download_track")]
    [Description(
        "Ask a download provider for one track of an album, into its Artist/Album folder, named as a whole-album "
        + "download names it. Nothing is filed or tagged; download_album afterwards finds the track and files "
        + "the folder. A track already on disk is skipped. Track ids come from get_offered_album.")]
    public async Task<string> DownloadTrack(
        string provider,
        string albumId,
        string trackId,
        CancellationToken cancellationToken = default) =>
        Answer(await AcquireEndpoints
            .DownloadTrack(provider, albumId, trackId, Get<AcquisitionService>(), Get<ICallerContext>(), cancellationToken)
            .ConfigureAwait(false));

    [McpServerTool(Name = "list_downloads", ReadOnly = true)]
    [Description("Downloads asked for: the active ones with their progress, and the last day's finished ones with what they fetched and filed.")]
    public async Task<string> ListDownloads(CancellationToken cancellationToken = default) =>
        Answer(await AcquireEndpoints
            .ListDownloads(Get<FonotecaDbContext>(), Get<IClock>(), cancellationToken)
            .ConfigureAwait(false));

    /// <summary>A handler's result as the tool's answer, or its problem document as the tool's error.</summary>
    private string Answer(IResult result) => result switch
    {
        INestedHttpResult nested => Answer(nested.Result),
        ProblemHttpResult problem => throw new McpException(
            $"{problem.StatusCode}: {problem.ProblemDetails.Title}. {problem.ProblemDetails.Detail}"),
        IValueHttpResult { Value: var value } => Json(value),
        IStatusCodeHttpResult { StatusCode: var status } => Json(new { Status = status }),
        _ => throw new InvalidOperationException($"No answer for a {result.GetType().Name}."),
    };

    private string Json(object? value) => JsonSerializer.Serialize(value, json.Value.SerializerOptions);

    private T Get<T>()
        where T : notnull =>
        services.GetRequiredService<T>();

    private static McpException Unknown(string kind, IEnumerable<string> allowed) =>
        new($"`kind` must be one of {string.Join(", ", allowed)}; got `{kind}`.");
}
