# Backend rebuild: design notes

Status: building the OpenSubsonic surface, one step at a time, when Chris says so (2026-12-02).

Worktree `.claude/worktrees/backend-rebuild`, branch `rebuild/backend`, from `f3c0687`
(`feat/smart-playlist-wire-and-booklets`). Uncommitted work in the main checkout is not in it.

## Starting point

C# lines at `f3c0687`, migrations excluded:

| project | lines |
| --- | --- |
| Fonoteca.Api | 53,408 |
| Fonoteca.Domain | 15,729 |
| Fonoteca.Providers | 8,237 |
| Fonoteca.Tagging | 3,610 |
| Fonoteca.Ingest | 2,552 |
| Fonoteca.Data (71 migration files besides) | 1,399 |
| download providers, contract, hosting | 2,614 |
| tests | 60,939 |

The frontend is joined to the backend only by `openapi.json`. Subsonic and `/mcp` are the other outward surfaces.

## Decisions

1. Why: the project started as Chris's own idea and moved towards standards, and it was vibecoded.
   Chris wants a clean restart, planned properly. This is not about particular features.
2. All four areas stay in view: organise, serve, acquire, maintain. No feature has been dropped.
3. Process: piece by piece. Chris steers and picks the next piece; Claude gives an opinion or tips
   when asked. No questionnaire.

## Current piece: architecture, structure, organisation (scalable, modular)

Basic features as Chris listed them:

- OpenSubsonic API, 100% conformance
- OpenSubsonic extensions for additional features
- Library management linked to ListenBrainz
- Library organisation based on audio and trustworthy sources
- Library expansion like Lidarr
- Extensible: features added from outside

### Settled on the features Claude raised

- Library organisation includes: writing back into the files, a person's say and refusals,
  quality, integrity and duplicates.
- Files are the only truth. Everything known about the music lives in the files and the folders
  beside them. A database may index it for speed; deleting it and rescanning loses nothing about
  the library.
- The backend serves an API for the UI and MCP for agents. MCP is very important.
- Accounts are not a feature of their own; they tie into OpenSubsonic conformance.
- Background work is a method, not a feature in this list.
- Moving over what cannot be recomputed belongs to library management linked to ListenBrainz.
- Data that is not about library contents (accounts, hearts, plays, follows) lives in the
  database; some of it can be filled from ListenBrainz.
- Conformance: video, podcasts, jukebox, chat, bookmarks and shares stay unwanted, given how the
  server is used.
- Extensible from outside: plugins adding features, providers, data sources and more.

## Structure (approved by Chris, 2026-12-02)

Modular monolith in .NET: one project per module, folders by feature inside it.

- `Host`: composition, configuration, sign-in, plugin loading.
- `Sdk`: the only thing a plugin references.
- `Kernel`: ids, identity keys, events, job contracts. Small.
- `Modules/Library` (disposable index; files lead), `Modules/Listening` (kept data, accounts,
  ListenBrainz), `Modules/Acquisition`.
- `Surfaces/OpenSubsonic`, `Surfaces/Api`, `Surfaces/Mcp`: translate only, no rules.
- `plugins/`: MusicBrainz, AcoustID, Qobuz and the rest, built-in ones included.

Dependencies: surfaces -> modules -> kernel. Modules do not reference each other; they meet at
small contracts and events. Plugins see only the SDK. The index and the kept data are separate
database schemas. Plugins load in-process: a plugin has the server's full
access and can crash it, so only trusted ones are installed. A provider in another language runs
as its own service behind a bridge plugin. Start with these three modules; split one only when it
hurts.

## OpenSubsonic surface

References: the OpenSubsonic spec and Navidrome only. What the surface puts out is the one thing
already decided.

Steps: (1) protocol and the System methods, built; (2) payload types, built; (3) endpoints one
category at a time, each asking a small interface of the owning module. Every category that is
wanted is built, and so are `getPlayQueue` and `savePlayQueue`, which the spec files under
Bookmarks; bookmarks themselves are not wanted.
The play queue is a new Listening interface, one queue per account (2026-12-04). A save is never
refused for its songs or `current`: a `current` that is missing or not among the songs becomes the
first, as in Navidrome. Songs the library does not hold, or the caller may not see, are kept and
skipped on reading; where the current one is skipped, the next one after it takes its place, else
the one before, from its start. A queue never saved is answered empty, dated the year 1.

Album and song lists are built, over new Library and Listening interfaces with nothing behind them.
`search2` and `search3` are built over a new Library interface. The deprecated `search` has no route
(2026-12-03): the spec leaves its result unwritten and Navidrome answers it 410. `search2` follows
the folder views: albums by their folders, other folders as artists.

Playlists are built over a new Listening interface; the host keeps them until it stops
(2026-12-03). Everyone sees their own and public ones and only the owner changes or deletes one;
an admin may in addition list another user's with `username`, which gives accounts an admin flag.
A song id the library does not hold refuses the whole request.

In the folder views, `getAlbumList`, `getStarred` and `search2` name an album by its own folder,
the deepest one holding all its files and no other music; an album without one, as where it lies
directly under a root or shares its folder, is left out (2026-12-03). What a client
hearts by folder is an album where the folder is an album's, else an artist: Chris's answer was to
follow the spec, whose `star` takes a folder as `id` and an album or artist of the tags as
`albumId` or `artistId`.

Media annotation (`star`, `unstar`, `setRating`, `scrobble`) is built over the Listening
interfaces; the host keeps what they record until it stops (2026-12-03). Songs, albums, artists and
folders carry the caller's `starred`, `userRating`, `playCount` and `played`, each left out where
there is nothing to say. An album folder's id is the album's: one mark shows in both views. Artist
folders stay apart from the artists of the tags. An id the library does not hold refuses `star`,
`setRating` and `scrobble` whole; `unstar` and `rating=0` take any id.

Media retrieval (`stream`, `download`, `getCoverArt`, `getAvatar`, `getLyrics`, `hls`) is built
(2026-12-03). Transcoding is the first real implementation in a module (`Library/Transcoding`, one
ffmpeg process for each stream, as many at once as there are processors): mp3, opus and aac, opus
where a client names no format or one not offered; `download` and `format=raw` send the file as it
is. Surround is mixed down to stereo. A transcoded stream has no length and no ranges, so `estimateContentLength` is not honoured.
`hls` links are signed for one segment,
expire after 12 hours and hold no credential; their key is new with each start. A user without a
picture is error 70. `getCaptions` is video and has no route. Files, covers and lyrics are a new
Library interface with nothing behind it; cover scaling is that implementation's job.

User management is built over new Listening interfaces; the host keeps the accounts until it stops
(2026-12-03). Chris chose: roles are enforced (`stream`, `hls`, `download`, `setRating`, changing
one's own password, and everything on other users takes admin); users can be limited to music
folders, so every Library read takes a `MusicScope` and what is outside it does not exist for that
user, playlists and now-playing included; the folders named are exactly the user's, also where all
were named, and a folder added later is not theirs; `maxBitRate` is enforced on `stream` and `hls`, also over
`format=raw`, and only ever lowers a bitrate, while `download` sends the file. Changing one's own
password with `changePassword` takes the settings role, an admin's too; an admin can still set it with
`updateUser`. HLS links name the account and are held to what it
may do when followed. Roles for excluded features are always false, the playlist role always true.
There is always one admin, names differ by more than case, and deleting a user erases their hearts,
ratings, plays and playlists.

Media library scanning (`getScanStatus`, `startScan`) is built over a new Library interface with
nothing behind it (2026-12-03). Chris chose: an admin or the settings role starts a scan, everybody
reads the status; `count` is the songs within the caller's folders.

Internet radio (`get`, `create`, `update` and `deleteInternetRadioStation`) is built over a new
Library interface (2026-12-03; since 2026-12-06 XSPF files in `Radio/` of the first music root, id
`ir-` plus the file name; a station's logo is the PNG of the same name beside its file, put there by hand, served by `getCoverArt` under the station's id, kept by an update and deleted with the station). Chris chose: stations are the
Library's, as files beside the music; stream and home page URLs are absolute http or https ones without whitespace or invisible format characters; an
update states the whole station, so a home page left out is removed. As the spec says, only an admin
changes them.

Artist and album info, similar songs and top songs are built over a new Library interface with
nothing behind it (2026-12-03). Chris chose: the Library owns all of it; the image URLs are signed
links to this server's own covers, holding no credential and expiring after 12 hours as the HLS ones
do; `getArtistInfo`, a folder view method, names similar artists by their folders and leaves out
those without one unless not-present artists are asked for. An artist not held has the id `-1`, as
in Navidrome. A count is at most 500.

`getIndexes` and `getMusicDirectory` show the real folders on disk, not a tree made from the tags as
Navidrome's do (2026-12-02).

The server runs with ICU, not .NET's invariant globalization, so the artist index can ignore accents
(2026-12-02).

Chris's decisions: all four ways of signing in (token auth needs a recoverable password); the
spec's version rule (errors 20 and 30), unlike Navidrome; failed sign-ins limited now; an xUnit
test project with ASP.NET's test host; jsonp callbacks are plain names only, no dots.

The `transcodeOffset`, `topSongsByArtistId` and `indexBasedQueue` extensions are built (2026-12-04).
Chris chose: `timeOffset` moves only a transcode, so whoever gets the original gets it whole and
seeks with ranges; an offset at or past the end plays the whole song; `getTopSongs` with an artist
id the caller cannot see is an empty list, and an id wins over a name. The queue is one, saved by
current id or by index: it keeps the index, so a song queued twice keeps its place.

The `playbackReport` extension is built (2026-12-04). Chris chose: a `stopped` report counts a play
at half the song or four minutes; it counts only against the same song still listed for that player
(account and client name), so a report sent twice counts once and one arriving after the next song
started is lost; a playback that never stops stays listed until 30 minutes past its planned end.
The rules are the Listening module's (`PlaybackRules`), the host's stand-in keeps the playbacks.

The `songLyrics` extension is built, versions 1 and 2 (2026-12-04). Chris chose: the Library hands
over a song's lyrics as the file has them, and the surface makes them meet the spec (no times on
untimed lyrics, cues in order and never overlapping, an end on every cue of a line or on none, one
main singer), so no source of lyrics can produce an invalid response. Lyrics are timed only where
every line has a start. `getLyrics` is unchanged.

The `transcoding` extension is built (2026-12-04). The decision is the Library module's
(`TranscodeDecider`); the surface reads the client's capabilities and signs what was decided. Chris
chose: http only, so an `hls` transcoding profile is passed over; flac is a target, from lossless
files only; a value the spec does not name is refused and a missing field is accepted. Transcode
parameters hold for one song as the file then was, for 12 hours and until the server restarts, are
not tied to an account, and obey the limit of whoever uses them. `getTranscodeStream` refuses with
HTTP statuses, as the spec asks.

The `sonicSimilarity` extension is built (2026-12-04) over a new Library interface with nothing
behind it. Chris chose: it is listed now, and a song not analysed answers an empty list. The order
of matches, their number, folder limits and a path's two ends are the interface's contract.

Payload types stay true to the spec (2026-12-02). Fields of Fonoteca's own extensions are added
later, each with its extension. The current server's 13 extensions of its own are a list of features
only: each is designed anew when its feature is built, and the client follows (2026-12-05).

## Library scan

Chris chose (2026-12-05):

- The index lives in PostgreSQL, in its own schema, through EF Core with migrations from the start.
  Tags and audio properties are read with ATL.NET.
- It reads only what the files and their folders say. No MusicBrainz, AcoustID or analysis.
- An album is the files in one album folder (disc subfolders included) that share an album tag.
- A song's id is a hash of its audio. Files with identical audio share the id and appear in each
  of their albums; asking for the song by id answers with one of them.
- An album's id comes from its folder and album tag. A scan that sees an album move tells
  Listening, so hearts follow.
- An artist is the MusicBrainz artist id, else the name ignoring case and accents; a name without
  an id joins the tagged artist where exactly one has that name.
- The scan runs at start, on `startScan`, and on a timer set in the configuration, off unless set.
- A scan saves wholly new files as it goes (every 500 read); what changed, left or moved is
  decided at the end. Only rows that differ are written.
- This piece covers everything the index backs: browsing, scan status, streaming, download, covers,
  lyrics, the album and song lists and search. Artist insights and sonic similarity stay empty.
- Names starting with exactly one dot are skipped; two or more are read ("...And Justice for All").
- Links in a music folder are followed for files: whoever can write there is trusted.

## Listening storage

The next piece: accounts, hearts, ratings, plays, playlists and play queues move from the host's
stand-ins into the Listening module, in its own PostgreSQL schema. Chris chose (2026-12-05):

- Passwords are stored encrypted, since token sign-in needs them back. The key is handed in at
  start, from a file path or setting that systemd credentials or a container secret supplies; it is
  never in the database, and the server refuses to start without it.
- On a database with no accounts the server makes an admin with a random password and prints it
  once.
- API keys are issued through the web API (below): named, shown once, kept as a hash, at most 20 an account.
- ListenBrainz is a piece of its own, built 2026-12-06 (below).

## ListenBrainz

Built in `Modules/Listening/ListenBrainz` (2026-12-06). Chris chose:

- Plays are sent, and history and loves are imported.
- The token is sealed in the database like passwords, set through the Listening interface; the
  link, import and unlink calls wait for the API for the UI.
- Import matches by recording MBID only; a recording on several songs goes to the earliest-added
  song. Finished plays and now-playing are both sent.
- The relay is woken by a kept play, a started song, a link and once at start, never by a timer; a
  failed send waits for the next wake. A refused (400) batch is dropped.
- A play carries a flag, waiting to be sent, so one committed late with a low id is still found;
  linking clears the flag on what was played before. A refused batch is sent again one listen at a
  time, so only the bad listen is lost. An import page ends one second past its oldest listen, so
  that second's other listens are read (the oldest is read twice; a page wholly in one second is
  passed over).
- Left open: the import pages through history, which ListenBrainz discourages in favour of its
  export; the loves field `recording_mbid` is checked against the test fake only; plays waiting when
  the flag was added are not sent.

## Insights

Built in `Modules/Insights` (2026-12-06, schema `insights`, `ConnectionStrings:Insights`); the Host
adapts it to the Library's `ILibraryInsights` (`InsightsFromOutside`). Chris chose:

- Biographies and notes from Wikipedia through MusicBrainz's Wikidata link, MusicBrainz's
  annotation where there is no article; similar artists from ListenBrainz labs (no token).
- Similar artists and similar songs are not from a service: they are sonic (see Sonic similarity).
  The ListenBrainz labs call, its options and its stored column are gone.
- Stored in PostgreSQL, asked by MusicBrainz id, refreshed when asked after a week. No timers: a
  stale row is answered as it stands and queued for the Host's `InsightsSchedule`. The first ask
  fetches inline and stores even "nothing found"; any service failure stores nothing.
- Top songs are not from ListenBrainz (its top-recordings call needs a token): they are the
  artist's songs ranked by the calling account's own plays, in the surface over `ILibraryLists`.
- Calls are gated to one a second per host, redirects are not followed, text is cut at 10,000
  characters, a request id that is no GUID is never asked.
- Folder ids give empty insights; no covers.
- A stale row is queued once until asked; the shared ask runs until the host stops and no caller's
  cancellation ends it; a failed ask is not asked again for a minute (`RetryFailedAfter`), the
  request being answered with nothing.
- MusicBrainz's wiki markup in a note is shown as plain text. Left open: albums with no release id
  get no notes (the tags carry only the release id).

## Sonic similarity

Built in `apps/server/src/Modules/Similarity` (2026-12-07, schema `similarity`,
`ConnectionStrings:Similarity`); the Host answers the library's `ISonicSimilarity` from it
(`SonicSimilarityFromVectors`), takes the songs from `ILibraryAudio` (`SongsToHearFromLibrary`) and
wakes it from `IScanFinished` (`ListenAfterScan`). Chris chose:

- The old model, Discogs-EffNet through Essentia's Python venv, one process a song, the 60 seconds in
  the middle. Settings `Similarity:PythonPath` and `Similarity:ModelPath`; either empty means no song
  is listened to. The model's file name tags each vector, and vectors of two models are never compared.
- A song is listened to after every scan and once at start, never on a timer: the run walks the
  library's songs by id, listens to each without a vector, and saves each as it goes. A song the model
  cannot hear is saved with no vector and not asked again; a song whose file is gone is left for later.
- Vectors are kept in PostgreSQL under the song's id (a hash of its audio, so a move keeps them), at
  unit length. Asking ranks them all, within the caller's roots, per request; nothing is cached.
  `findSonicPath` is one scan: points at even steps along the line between the two vectors, each
  snapped to the nearest song, a song nearest two steps kept at the first.
- Artist-level answers (decided by Chris: sonic replaces ListenBrainz): `getSimilarSongs` are the
  songs nearest the middle of the artist's own vectors, nearest first, the artist's own among them;
  similar artists are the artists of the 300 songs nearest that middle, not counting the artist's own, weighed by the sum of their
  songs' similarity. Both within the caller's scope; empty where nothing was listened to.
- A song the model crashes on (an exit other than a missing model, a missing Essentia or an
  unreadable audio file) is not stored and is asked again next run; three in a row end the run. A
  run that has walked the whole library drops the vectors of songs it no longer holds, but not when
  it saw no songs at all.
- Left open: one reader ranks, which the old server measured at about 7 s for 100,000 songs (four
  readers in parts were 3 s); two songs
  of one recording with different audio are both neighbours; the real Python run and the Host adapters
  are untested here beyond one hand run of the script; a Host adapter
  (`InsightsFromOutside`) answering artist-level questions is untested.

## Web API

Built in `Surfaces/WebApi` (2026-12-07), JSON under `/api`, for the web client. Chris chose a cookie
session, named API keys shown once, a new surface project, and avatars resized to 256 px:

- Sign-in is `POST /api/session`; the token is random, kept as a SHA-256 hash, lasts 30 days from
  last use, and travels in an HttpOnly, SameSite=Strict cookie (`Secure` where the request is https;
  behind a proxy set `ASPNETCORE_FORWARDEDHEADERS_ENABLED`). A new password ends every session of
  the account. Unsafe requests from another site are refused (`Sec-Fetch-Site`, `Origin`).
- Wrong passwords share the OpenSubsonic door's limiter (`SignInLimiter`, now in Listening): five
  failures per address and name lock both doors for a while, answered as a wrong password.
- An API key is for OpenSubsonic's `apiKey` only; the web API does not take one.
- Own account: password (needs the settings role and the current password), API keys, picture (PNG,
  JPEG or WebP by its bytes, at most 1 MB, resized to 256 px), ListenBrainz link, unlink and import.
- Administration (admin role): list, add, change roles, email, bit rate and music folders, set a
  password, delete. A null folder list gives an account all folders, including later ones: this is
  the way back to all that OpenSubsonic's `updateUser` lacks.
- Scan: anybody reads the status within their folders; admin or settings starts one.
- Chosen without asking, for Chris to overrule: links to images stay signed with a key new at each
  start (they expire on restart); plays waiting when the waiting flag was added are not sent (the
  branch was never deployed); a slow client's transcode slot is freed by Kestrel's minimum response
  rate (not measured here).
- Left open: no rate limit on the other endpoints, no sign-in history shown to the account, no
  OpenAPI document yet.

## Acquisition: Download

First slice of Acquisition (2026-12-09); Follow and Wanted came next (below), Upgrade is a later piece. Chris chose:

- Download only. Providers are separate HTTP services answering contract v1
  (`docs/download-providers.md`); the module holds its own copy of the records, a client and a
  token per provider. No plugin Sdk yet.
- A download lands first in an inbox folder, and is filed automatically after a check. The shop's
  facts are not written as tags (Library has no tag writer): files carry only what the provider's
  files hold, and are named from the provider's album facts.
- A held album is asked about each time: the download waits for a person's answer, then files a
  second copy or goes away.
- Filing goes to one configured root (`Acquisition:TargetRootId`, default the first).

Chosen without asking, for Chris to overrule:

- Module `Fonoteca.Acquisition`, schema `acquisition`, `ConnectionStrings:Acquisition`; the files are
  the truth of a download, its table only the job list.
- One download at a time; a restart resumes a job from the provider's download id. The downloads table is the job list and may be dropped; the follows and dismissals beside it are standing intent and may not.
- The check: no track failed, at least one file, every file's size equals what the provider
  announced, every extension an audio one. A failed, cancelled or finished job stays in the list for a week
  (`KeepEndedFor`); a failure removes its inbox files, except a failure while filing, which leaves
  them where they are, since some are in the library already.
- Layout `Artist/Album/[D-]NN Title.ext`, the disc shown only where the album has more than one;
  every segment cleaned of what a file name cannot hold and cut to 200 UTF-8 bytes.
- Held means: the target folder exists, or the library names an album of the same folded title
  under an artist of the same folded name (Host adapter over Library). Yes files it as
  `Album (2)`, `(3)`, never over anything.
- A scan is started once an album is filed.
- Web API under `/api/downloads`, admin only. MCP has no surface yet.

## Acquisition: Follow and Wanted

Chris chose (2026-12-10): Follow and Wanted together, Upgrade later; each account follows its own
artists; Wanted finds releases by asking the download providers' own search; an artist is followed by
name; the providers are asked when a person asks, and an answer is kept a day; an album is wanted
where its artist's name matches and the library holds no album of that title.

Chosen without asking, for Chris to overrule:

- An artist is a name (folded: case and accents) as typed, 1 to 200 characters, so one may be followed
  before the library holds a song of theirs. An account follows at most 500.
- Follows are in the `acquisition` schema with the account's id as text, no foreign key: another
  module's schema. Deleting an account leaves its rows, which nothing reads.
- What a provider answered for an artist (the first 25 results of searching the name) is kept per
  artist and provider, shared by every account, and is replaced by a refresh once older than a day. A
  provider that fails keeps its earlier answer and is listed as a problem until it answers.
- Wanted keeps only results whose artist folds to the followed name, groups them by folded title across
  providers, and drops those the library holds (`IHeldAlbums`, asked at each read) and those the
  account dismissed. A dismissal is the account's own and can be undone.
- Any signed-in account may follow, read and refresh (a refresh searches only its own followed
  artists, at most once a day each, so its cost is bounded); starting a download stays admin only.
- Web API: `/api/follows` (GET, POST `{name}`, DELETE `?name=`), `/api/wanted` (GET),
  `/api/wanted/refresh` (POST), `/api/wanted/dismissals` (POST `{artist,title}`, DELETE
  `?artist=&title=`). MCP has no surface yet.
- Left open: an artist with more than 25 albums shows what the provider ranks first; the library is
  asked once per candidate album at each read; no release type, so singles and EPs are wanted too.

## Plugins

Chris chose (2026-12-09), after asking how extensible the server is (it was not: `src/Sdk` and
`plugins/` held READMEs only; the one seam was a download provider as an HTTP service):

- A plugin can add a download provider or a data source for Insights. Nothing existing moves: the
  HTTP providers stay, and MusicBrainz and Wikipedia stay inside Insights as the first source.
- Plugins are folders of DLLs under `Plugins:Path`, each loaded in an `AssemblyLoadContext` of its own
  that shares only `Fonoteca.Sdk`; loaded at start, no hot reload.
- A plugin's settings are kept by the server in PostgreSQL (schema `plugins`), set through the web
  API. Secrets are sealed with AES-GCM under a key from `Plugins:SecretKeyFile` or
  `Plugins:SecretKey`, separate from Listening's; the API never returns a secret, only whether it is
  set, and saving one without a key is refused.
- Data sources answer in a set order: MusicBrainz and Wikipedia first, and only where they have no
  text the plugins' sources by folder name, the first with text winning along with its own link
  (web addresses only). A plugin source that fails is skipped and logged.

Chosen without asking, for Chris to overrule:

- `Fonoteca.Sdk` is the only assembly a plugin references; modules may reference it too. It holds
  `IPlugin`, the setting declarations, `IDownloadProvider` (contract v1 as an interface, with its
  records, moved out of Acquisition) and `IFactSource`.
- A plugin is trusted with the server's full access, as DESIGN.md says. An installed plugin starts
  disabled until an administrator enables it, which takes effect at once (a plugin registers at
  load and is gated on every call); a plugin that fails to load is listed with its error
  and stops nothing else.
- A plugin's provider id is the plugin's id; it may not equal a configured HTTP provider's.
- New module `Fonoteca.Plugins` (loading, settings, enabling, schema `plugins`,
  `ConnectionStrings:Plugins`); the Host wires what it finds into Acquisition and Insights.
- Web API `/api/plugins`, admin only.

## Shared contracts for the admin screens

Built 2026-12-10, from Chris's decisions for the server admin UI. New project `Fonoteca.Kernel` (no
packages) holds: a job contract (`JobProgress`, `IJobSource`, and `PassFlow`, the one flow Scan, Identify,
Enrich, Attribute, Probe, Analyze, Write tags); `INeedsYouSource` with five kinds (unidentified, duplicates,
incomplete, upgrades, damaged), summed with zero for a kind nobody reports; `LibraryEvent` (sentence,
counts, follow-up `Show` or `Undo` with target ids, album or folder scope) with `IEventSource`; and
`ISystemFacts`. The Host adds the sources up (`PassesFromModules`, `NeedsYouFromModules`,
`EventsFromModules`) and answers `ISystemFacts` from `System:FileWritesAllowed` and the providers' secrets.

Chosen without asking, for Chris to overrule:

- A step no source reports is `NotAvailable`; only the scan reports so far (`ScanAsPass`, running or
  idle, songs reached, no total, no start time, not cancellable). A report of a pass outside the seven is
  dropped.
- Needs-you counts are library-wide, not within an account's folders, and no module reports yet, so
  every count is 0. Events have a contract and an aggregate but no endpoint and no store yet.
- `GET /api/system` gives provider secret state to an administrator only. Nothing writes files yet, so
  `fileWritesAllowed` gates nothing; whether it also gates upload, trash and replacement is open.
- The web media route sends the original unless the account's bit rate limit is below the file's, then an
  Opus transcode as `stream` would; it takes no `format`, `maxBitRate` or time offset.
- OpenAPI is written by hand in `Surfaces/WebApi/OpenApi` (no package added). Left open: responses are
  typed only for routes that say `Produces` (the new ones); older routes show an untyped 200; error
  responses are not described; the document is public.

## MusicBrainz source

Built 2026-12-10 in `Modules/Insights` behind `Fonoteca.Sdk.MusicBrainz.IMusicBrainz`, for the
Identify, Acquire (release dates and types) and artist-detail screens, which have no MusicBrainz client
otherwise. Wikipedia biographies stay as they were (`IOutsideFacts`).

Chosen without asking, for Chris to overrule:

- A found answer is never asked again (rule 1 of the old server); "no such thing" is asked again after a
  week; a failure throws and stores nothing. So a new release by a followed artist does not reach its
  stored release-group list: left open, a refresh policy for artists is needed before monitoring relies on it.
- An artist is a lookup plus a browse of its release groups, at most 20 pages of 100; one request a second,
  so a first ask of a large discography takes several seconds.
- Dates stay partial strings. Release search takes MusicBrainz's Lucene syntax and is not kept; a pasted
  MBID is not special-cased, and the public server's search is what answers it.
- No read endpoint under `/api/library/artists/{id}/musicbrainz`: no screen needs one. The Host adapts
  `IMusicBrainz` where a module needs it.
- Not built: recordings, labels, genres and cover art lookups; the fit rule that compares a folder with a
  release's track lengths (Library Identify's, pure, not part of this piece).

## Library catalogue API

Built 2026-12-10: `/api/library/{artists,albums,songs,folders,files,search,summary}` over the Library module's
`Catalogue/` (see its README for the rules). Chosen without asking, for Chris to overrule:

- Upgrade status means lossy only; "lossless below what exists" needs a shop and stays on Acquire.
- Duplicate means the same folded name and billing twice in the caller's folders.
- Cover health counts a cover file or an embedded picture, not the archive.
- Works come from the Song.Works and Song.Composer tags and have no id; no page opens one.
- Wanted on a release group is by folded artist and title from the existing wanted list until the
  per-account want keyed on release group exists.
- The artist list is paged in memory over the caller's artists: fine to tens of thousands, not measured.
- Open: other editions of an album need a release-group browse in `IMusicBrainz`; no per-file "edited
  fields" yet; the downloads endpoints do not yet use the shared quality text.

## Library: duplicates, incomplete albums, damaged files

Built 2026-12-10 in `Modules/Library` as Needs-you sources, with `/api/needs-you/{kind}` queues (see the
module READMEs). Library now references Kernel and reports `INeedsYouSource` and the Probe `IJobSource`.

Chosen without asking, for Chris to overrule:

- Duplicate: same recording id and folded album tag in two album folders; no recording id, never one.
  Answering keeps the chosen copy and removes nothing (trash belongs to the file manager).
- Incomplete: judged against the MusicBrainz release the files name, by disc and position, by count
  where numbers are missing; no release or MusicBrainz down means not listed. Accept-as-is stands
  while the album is as short as it was.
- Damaged: one ffmpeg decode per file, kept with the size and time it was decoded at; started after
  every scan, never on a timer; ffmpeg missing ends the pass marking nothing. Leaving a file out stands
  while the file is unchanged.
- Answers are in `library.Decisions` and `library.Integrity`, not rebuilt by a scan; the library schema
  is no longer wholly droppable. Questions are library-wide; answering is an administrator's.
- Left open: the incomplete count asks MusicBrainz per album on a first read; FLACs with a trailing ID3v1
  tag read as damaged; two copies in one folder are not a duplicate; no "better copy" mark; undoing an
  answer has no endpoint.

## Library: identify

Built 2026-12-10 in `Modules/Library/Identify` as the unidentified Needs-you queue, with
`/api/needs-you/unidentified` (see the module README).

Chosen without asking, for Chris to overrule:

- Unidentified is the existing rule: a folder with songs held by no album. A person's answer (file, not an
  album) is kept in `library.Decisions` and stands while the folder's count of such files is unchanged.
- Skip keeps nothing and the folder stays open, as the screen says.
- "Choose album, check files" are reads (candidates, compare, preview); only the decision writes, and it
  keeps `{release, disc, leftOut}` without moving or tagging anything: no writing planner exists, so the
  preview is the pure plan itself. When the writer is built it reads the kept answers.
- A file's length fits within 2 s; an unknown length never fits. Files are seated by track tags when all
  are distinct, else by order. A title is corrected on any character difference.
- Filing is refused while a file has no track on the disc until a person leaves it out.
- Left open: release cover, continuously numbered multi-disc rips, paging the open list, undo of an answer.

## Library: writing and organise

Built 2026-12-10 in `Modules/Library/{Writing,Organise}` with endpoints under `/api/library` (see the module
READMEs). One planner (`TagPlanner`) makes the per-file diff for the album screen and for the filing of an
unidentified folder; ATL writes on a hidden copy, reads it back and replaces the file only if it reads as meant;
one journal (`library.Journal`) keyed by song id serves history and undo to here.

Chosen without asking, for Chris to overrule:

- `System:FileWritesAllowed` gates tag writes and filing (a recorded dry run when off). Rename, trash and upload
  are not gated, as in the old server: one click on a named entry, reversible from the journal.
- Rename and upload leave the index rows to the scan they start; trash deletes the rows at once. Playlists hold
  song ids, so nothing is repointed; m3u8 playlist files do not exist yet.
- Undo to here stops at the first entry it cannot step back and leaves the older ones. Tag undo is an
  administrator's, as are rename and trash; tag edits are the cover art role's or an administrator's.
- Filing writes the files before it keeps the answer, so a taken place leaves the question open; with files left
  out the folder is tagged and not moved. Its journal entries are by `filing`.
- Unreadable or unwritable files are named in the result and left alone; the others are written.
- Trash needs `Library:TrashPath`, outside the music roots; a folder cannot be trashed across disks.
- Test helpers now clear Npgsql pools on dispose: the suites ran out of PostgreSQL clients.

Left open: ATL's date re-rendering is caught only by ATL's own read-back; a second copy of a song is never
written; no per-file "edited" marks; no history across albums endpoint (the journal feeds the event list).

## Acquisition: Wants, Upgrade and download details

Built 2026-12-10 for the Wanted and Downloads screens. Chris chose: a want keyed on release group, stored beside
follows and dismissed like the rest. Chosen without asking, for Chris to overrule:

- A want is artist and title (folded) with a year and a MusicBrainz release group where known; the folded names are
  its key, the id is kept for the screen. 500 an account. Listed as `Requested` with what providers offer of it;
  one nobody offers is still listed, with no offers. A followed artist's album that is also wanted shows once, as wanted.
  Dismissing hides a want too. Wants add their artists to a refresh, sharing the follows' day-old searches.
- Upgrade: the library tells Acquisition each album's measured tier (`ILibraryHeldQuality`, adapted by the Host). Better is a
  higher tier (lossy, CD, hi-res) and never fewer tracks. Lossy to lossy at a higher bit rate is not an upgrade. The
  offered tier is the provider's claim. Matches are stored per held album and provider for a week, 25 albums per
  refresh, shared by every account, so a big library fills over several refreshes; any signed-in account's refresh
  asks them. Held albums whose title or artist were retagged since are rechecked at each read.
- Replacement: admin, refused (409) unless file writes are allowed, `Acquisition:ReplacedPath` is set and the offer is
  the same album and an upgrade; no track selection. Old files are archived under `ReplacedPath/<job>/<root>/` and the new
  ones filed in the old folder; non-music files there stay. File writes switched off before filing fails the job with the
  old files untouched. The archive is not measured against the new files (no probe in Acquisition): the claim is trusted.
- Wanted rows carry `reason`, the offers' format text and `canDownload` (one provider info call per provider per read);
  the track list with held marks is a separate read, one provider call per opened row, not per row. A mark is a title alike or
  the same disc and number, so a track renumbered on the shop's side can be marked wrongly.
- Downloads: pause is per job at the next track and keeps files and the provider's copy; pause all pauses queued and
  fetching; resume puts them back in the queue. Retry resets the same job (tracks and replacement kept) and is refused while
  another job of the album is active. "Open album" is found lazily after a scan; null until then.
- The estimated size of a queued download assumes FLAC at 60% of PCM and stereo; it is shown as an estimate.
- Left open: no paging of wanted rows (an all-lossy library lists every matched album); stored matches of albums the library
  no longer holds are never pruned; upgrades are not yet a Needs-you kind; no live push of progress (clients poll);
  the Acquisition test and Library test helpers clear Npgsql pools on dispose as the other suites do.

## Release calendar and artist facts

Built 2026-12-10 for the Home "Releases" list and the Artist biography tab (see the Library and Insights READMEs).
`GET /api/library/releases?from=&to=` answers dated, typed releases with `isUpcoming`, `isHeld`, `isFollowing` and
`isWanted`; Want is the existing `POST /api/wanted/wants`. Artist facts gained gender, birth place, IPI, rating, genres,
tags, relationships with years and qualifiers (artists and labels) and links with an ended flag and the Concerts and
Images kinds. `IMusicBrainz` gained `FindKeptArtistAsync` and `AskArtistAgainAsync`.

Chosen without asking, for Chris to overrule:

- The design shows rows without "Following", so the calendar covers every library artist with a MusicBrainz id and
  marks the followed ones, not only the followed. A followed artist the library holds no song of has no id and is absent.
- This is the refresh policy the MusicBrainz section left open, for the calendar only: kept artist answers older than a
  week are asked again, three artists a read, never-asked first. Artist pages still read the kept answer for good.
- Only a full date is on a day; "2026-12" is not placed. Kinds outside the six (Remix, Broadcast, Other) are left out.
- Wanted on a row is by folded artist and title, as the discography does it, not by release group id.
- Relationship wording is a small table by type and direction; types it does not know show their own name.
- Left open: a first read of a big library is several reads before the calendar is whole; nothing warms the artists in
  the background; stored artist answers from before this piece show no rating, IPI or tags until asked again.

## Open

- Facts no tag holds today (other editions and their track lists, refusals, artist relations):
  each is written beside the music, fetched again when needed, or dropped.
- What the plugin SDK offers and what a plugin may touch.

## Activity and flow

Built 2026-12-10 for the Activity screen (and the Passes widget, which already read `GET /api/passes`).

- New module `Fonoteca.Activity`, schema `activity`, `ConnectionStrings:Activity` (must now be set): the
  store behind the Kernel's event contract. Modules append through `IEventLog`; `GET /api/activity` reads it a
  page of whole days at a time (`before` is the instant to continue from, `days` 1 to 14 and 3 by default,
  `utcOffsetMinutes` so a day begins where the reader's does, `album` or `folder`); `POST /api/activity/{id}/undo`
  (administrator) hands the event to the `IEventUndo` of the module that appended it.
- Wired: the Library appends for tag writes, renames, trash and upload (the journal's sentence, scoped to
  the album, `Undo` follow-up unless a dry run), each scan (`Library.Scan`, "nothing changed" included) and each
  probe run that checked files; Acquisition appends a download filed or failed. The Library's journal is no
  longer an `IEventSource`: one list, no duplicates.
- Flow: `GET /api/passes/flow` (steps, whether the flow runs, last full run finished, `fileWritesAllowed`,
  `runsAfterScan`) and `POST /api/passes/flow` (administrator; body `{ "pass": "Probe" }` for one step, none for
  the whole chain; 202, 409 where the flow is running or the step has no module, 400 for a name that is not
  one of the seven). `GET /api/passes` is unchanged.

Chosen without asking, for Chris to overrule:

- Only Scan and Probe are steps with a module behind them. Identify, Enrich, Attribute, Analyze and Write tags
  report not available, are skipped by the chain and refused by hand. There is no library-wide tag-write pass
  (writing is per album or folder), no enrichment pass and no attribution pass; Similarity's listening is a
  long-running loop and was not made a step. Each lands by registering an `IJobSource` and an `IPassRunner`.
- The flow runs after every scan that it did not start itself (`System:RunFlowAfterScan`, default true), from
  Identify on. "Last full run finished" is the time of the newest `Flow` event, so it survives a restart. A run
  where a step is skipped as not available still counts as a full run; a stopped run does not.
- Undo of an event steps back its journal entry and every later one of the album, as the album's own undo
  does, and is `Undone` only where its own entry was. Undoing from the album's history screen does not mark the
  event; the event's next undo answers "already undone" and then marks it.
- An event's `Show` follow-up is not produced by any module yet: no target ids are agreed (a scan's new folders
  and a download's album are not known where the sentence is written).
- A day is a day of the reader's offset, sent by the client; no time zone is stored for an account.
- The log is not pruned. A scan every interval adds one row; prune by age when that matters.
- `Cancel` of the flow as a whole is not built; a step's own cancel stays through `IPasses.CancelAsync` (the
  probe only).
- The OpenAPI generator now writes `DateOnly` as a `date` string (`Surfaces/WebApi/OpenApi/SchemaGenerator.cs`).

## Playlists as files

Built 2026-12-10 in `Modules/Library/Playlists` (see its README), `Surfaces/WebApi/Playlists` and two Host adapters.
Chris chose: m3u8 files lead, in `Playlists/` of the library root, paths relative to the file. Chosen without
asking, for Chris to overrule:

- No table indexes the files: the song id and recording ride in the file as comments, so a line follows its song
  after a scan, and the list is one batched lookup of every path. The Listening playlist table and store are
  unused by the host and left in place; dropping them needs a migration.
- A playlist has an owner and a public flag only where a header comment says so. Made on the web, it has none and
  every account sees and changes it; made over OpenSubsonic it is private to its account. Deleting an account no longer
  erases its playlists (they are files). `PlaylistAccess` now treats an empty owner as everybody's, and OpenSubsonic
  answers no `owner` for one.
- Writes need `System:FileWritesAllowed` and a mounted root (a root with only `Playlists` in it looks unmounted); with
  writes off a change is refused (409), and saving smart rules is a dry run. Over OpenSubsonic a refused write is a
  generic server error.
- Smart rules are a tree with all/any and nested groups (the design draws only "all"), over the fields the index
  holds as columns; no credits, moods, BPM or loudness fields. Random order is fixed by a seed in the rules. Text is
  compared folded, a path without case. A song is in once, as its best copy.
- Improve: a missing line is matched by folded title and artist (artist ignored where the line has none), not by
  recording id; better quality is Acquisition's upgrade offers for the caller's account, suggested only; repeats
  are one recording id or one title and artist, the first kept. A smart playlist has no Improve.
- Delete moves the file to `Library:TrashPath`; none set refuses (409).
- Left open: a playlist of the web's own has no owner, so there is no private web playlist; the `.m3u` of another
  program stays `.m3u` when written; songs outside an account's folders are missing lines to it; no paging of the
  list; a smart playlist is rewritten after every scan only where its text differs.

## Accounts display and roles (2026-12-10)

- An account has a display name, stored (`AccountRow.DisplayName`, migration `AccountDisplayName`) and null until
  set; the API shows the username in its place, so no backfill. Set through the administrator's account save
  (`displayName`, at most 100 characters, blank clears it).
- The account view also carries `roleText`, the web's line: Admin, Settings, Upload, Download, Covers, Play in
  that order, joined with ", ". Stream is "Play". The playlist role is always true so "Playlists" is not shown;
  Comment has no label in the design and is not shown.
- `GET /api/accounts` is administrator only (403 otherwise, the settings role does not open it). The web router
  holds the Settings accounts page to the same rule.
- Left open: a person cannot set their own display name; OpenSubsonic does not serve it.


## Works and composers from tags

Chris's decision: works and composers come from the `Song.Works` and `Song.Composer` tags first, MusicBrainz later.

- `GET /api/library/works`, `/works/{id}`, `/composers`, `/composers/{id}`, in `WorkEndpoints`, shaped to `apps/admin/src/api/works.ts` and `artists.ts`.
- A work is its tagged MusicBrainz work id, else its lower-case name (as search and Home count them); its id is `wk-` and a hash of that key. A kind ("Symphony") is read from the title only where the title states one; no tag names one.
- A composer is an artist the index holds with the `composer` role and a song in scope whose composer tag spells the artist's name (folded). The id is the artist's, so the portrait is served under it. `born`/`died` are null until MusicBrainz is asked.
- Writers on a work are the composers of its songs plus any `lyricist` credits. The scan reader does not yet surface a `lyricist` tag as a credit (ATL does not list it among the additional fields), so no lyricist shows today.
- Lists read every named work once per request and filter, sort and page in memory, as the artist list does; not measured at 100,000 tracks.
- Not built: "not in your library" works or composers. Tags only name what is held; the data waits for MusicBrainz.

### Host start, settings pages and the smart-field kind

- The host hung before listening because `ActivityLog` took every `IEventUndo` in its constructor, and the Library's undo is itself built on `IEventLog`: a singleton cycle that deadlocks rather than throws. The log now asks for its undoers when an undo is requested (`EventLogResolutionTests` guards it). `Acquisition:InboxPath` unset is refused at start with its name, where it had stopped the host from a background service.
- `SmartValueKind` carries `JsonStringEnumConverter` as the other wire enums do, so `GET /api/playlists/smart/fields` says `"Number"`, which `apps/admin/src/api/playlists.ts` types.
- Settings: API keys (the account's own, over `/api/account/api-keys`) and Appearance (the shell's theme, kept in the browser) are pages; Connections and Library say the server offers nothing there yet.
- Known gap: the Downloads screen's "Uploading to Files" group needs upload state that is local to the Files component; nothing shares it, so the group is not shown.
