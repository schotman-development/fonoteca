# Writing a download provider

A download provider is a small HTTP service. Fonoteca asks it what it has,
asks it to prepare an album, then pulls the bytes. Nothing here is Qobuz-specific:
`apps/api/src/Fonoteca.Provider.Qobuz` is the reference implementation, and
`Fonoteca.Download.Contract` holds the records both sides share. The design record
is ADR 0023.

## Configuring one

```
Fonoteca__Acquisition__Providers__<id>__Url=http://localhost:5200
Fonoteca__Acquisition__Providers__<id>__Token=<shared secret>
```

`<id>` is lower-case, becomes the URL segment (`/api/acquire/<id>/albums`) and the
provenance recorded on anything filed from it. The token is sent as
`Authorization: Bearer <token>` on every call. A provider refuses to start without
one. Secrets go in systemd credentials, not the environment file.

## The contract (v1)

JSON, camelCase, numbers as numbers. Errors are RFC 9457 problem documents; the
`detail` is shown to a person.

| route | answer |
| --- | --- |
| `GET /v1/provider` | `{ id, name, version, describesAlbums, configured, canDownload, problem? }` |
| `GET /v1/albums?query=&limit=` | `[{ id, title, artist, year, trackCount, coverUrl, quality }]` |
| `GET /v1/albums/{id}` | the summary plus `artists[]`, `releaseDate`, `releaseType`, `label`, `barcode`, `discCount`, `tracks[{ id, disc, position, title, performer, performers, composer, isrc, durationMs, available }]` |
| `POST /v1/downloads` `{ albumId, trackIds? }` | `{ id }`. Starts any preparation the provider needs. |
| `GET /v1/downloads/{id}` | `{ state: preparing\|ready\|failed, progress 0..1, message?, tracks[{ id, state: ready\|skipped\|failed, reason?, extension, sizeBytes?, quality? }] }` |
| `GET /v1/downloads/{id}/tracks/{trackId}` | the audio bytes. `Content-Length` is required. 404 means "not on offer", with the reason in the problem `detail`; the track is skipped. |
| `DELETE /v1/downloads/{id}` | the provider forgets the download. Idempotent. |

`quality` is `{ lossless, bitDepth?, sampleRateHz?, codec?, bitrateKbps? }`: a
ceiling the provider claims. Fonoteca measures what arrives and decides on that: the probe decodes the file, then the analysis decode (ffmpeg's `astats`, the one the Analyse pass runs) reads the bits the audio really uses, so a 16-bit file padded into a 24-bit container ranks as 16. Where ffmpeg cannot run, nothing is replaced.

### Rules a provider can rely on

- Fonoteca never retries `POST`/`DELETE` on its own: a `POST /v1/downloads` that
  fails (5xx, dropped) fails the download with the provider's message.
- A download that stays `preparing` with no change in progress or message for
  `Fonoteca:Acquisition:PrepareTimeoutMinutes` (default 30) is failed; so is one
  reporting a state other than `preparing`, `ready` or `failed`, and one in which
  every track failed.
- Ids (album, download, track) must be non-blank, at most 200 characters, free of
  control characters, and not `.` or `..`, which URL handling collapses. Text
  Fonoteca receives has control characters (NUL included) removed and is cut to
  500 characters before it is stored.
- A `5xx` or a timeout on a track fails that track. A `4xx` other than 404 on any
  call stops the album (a bad credential should not be tried once per track).
- `extension` must be an audio extension Fonoteca recognises, and the body must be
  exactly `Content-Length` bytes, or the file is discarded.
- A download id is the provider's. It may keep no state (the Qobuz provider encodes
  the album and tracks in the id), so a restart on either side resumes.
- Ids Fonoteca sends are always ones the provider returned; ids are URL-escaped.

### `describesAlbums`

`true` means the provider's album data is an authority (a shop's: barcode, ISRCs,
credits). Fonoteca files the download under it and writes its tags at once, as
ADR 0011 describes. `false` means the files land under `Artist/Album` and the
library passes decide what they are, as for any file put in the folder by hand.
Declare `false` unless the metadata is as good as a record label's.

## The providers in this repository

| id | project | `describesAlbums` | needs |
| --- | --- | --- | --- |
| `qobuz` | `Fonoteca.Provider.Qobuz` | true | a Qobuz account (`.env.example`) |
| `youtube` | `Fonoteca.Provider.YouTube` | false | yt-dlp, Deno, ffmpeg on `PATH` (`docs/toolchain.md`) |
| `torrent` | `Fonoteca.Provider.Torrent` | false | Prowlarr and qBittorrent, running anywhere this service can reach |

### YouTube

Searches YouTube Music's albums and fetches each track's best audio stream with
yt-dlp, unchanged: `--audio-format best` copies the stream into the container it
belongs in (Opus, usually), so a lossy source is never encoded a second time and
the provider claims lossy quality, which never replaces a lossless album. Titles,
the artist (the channel most of the tracks came from) and the track order are all
YouTube gives: no year, label or barcode, hence `describesAlbums: false`. Each file
carries yt-dlp's own embedded title and artist tags, so a folder the passes cannot
identify still gets songs from its tags.

A download's state is its directory under `YouTube__WorkPath`: `request.json`, the
audio, and a `.done` or `.failed` marker per track. A restart on either side loses
nothing; a status read that finds unfinished tracks with nobody fetching them
starts the fetching again. Progress moves a track at a time. Directories nobody
came back for are removed after a week, at start.

### Torrent

Searches through Prowlarr (`/api/v1/search`, audio categories) and downloads
through qBittorrent's WebUI. Each seam is an interface (`ITorrentIndexer`,
`ITorrentClient`), so a Torznab indexer or Transmission is one more
implementation, not a rewrite. An album's id is its **info hash**, 40 lower-case
hex; a result is on offer only after a search listed it, and results and
`.torrent` files are kept in memory for an hour. The download link Prowlarr gives
carries its API key, so it never leaves the provider, and a `.torrent` is fetched
only from Prowlarr's own host and port, capped at 5 MiB, and kept only if the
SHA-1 of its `info` dictionary is the id it was offered under.

Artist, album, year and quality are read from the release name and are claims
(lossless only where the name says FLAC and the like). Tracks come from the
`.torrent`'s file list: the audio files sorted by path, ids `t0`, `t1`, ...; a
magnet-only result has none until it is downloaded. A torrent that holds the same
songs in several formats lists every file. `describesAlbums` is false, so the
files land under `Artist/Album` and the passes decide what they are.

A download adds the torrent to qBittorrent under the category `fonoteca` and a tag
`fonoteca-<download id>`, and writes `<download id>.json` (album, title, asked
tracks) under `Torrent__StatePath`. The tag and that file are the only state, so
a restart on any side resumes. Status is `preparing` with qBittorrent's progress
until the torrent is complete and seeding, then `ready`; a file is listed ready,
and served, only if it is a plain file of exactly the size qBittorrent reports, with
no link on its way and inside `Torrent__DownloadsPath`. Forgetting a download takes
its tag off and leaves the torrent seeding.

Names, as that service sees them (secrets as systemd credentials or env, never in
this file):

- `Provider__Token`: the bearer token, as for the others.
- `Torrent__ProwlarrUrl`, `Torrent__ProwlarrApiKey`.
- `Torrent__QBittorrentUrl`, `Torrent__QBittorrentUsername`, `Torrent__QBittorrentPassword`.
- `Torrent__DownloadsPath`: qBittorrent's save path **as this service sees it**;
  `Torrent__SavePath` is the same directory as qBittorrent sees it, if the two
  differ (a container).
- `Torrent__StatePath`, `Torrent__Category`, `Torrent__MinSeeders` (default 1),
  `Torrent__SearchResults` (default 25).

Ceilings: a finished download is copied into the library and the torrent keeps
seeding, so an album is stored twice until it is removed from qBittorrent.
qBittorrent 5 answers 401 where 4 answers 403, and wants the WebUI's Host header
to match its port; both are handled.
