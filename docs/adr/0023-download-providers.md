# 0023 — Downloads come from providers, and run in the background

**Status:** accepted, 2026-11-27

## Context

Acquisition was Qobuz all the way down: the service that fetched files was the
Qobuz client, and filing, replacement, the endpoints, the MCP tools and the
screen all took Qobuz's types. The owner asked for the download part to be
extensible — bring your own provider — with Qobuz rebuilt as one, and YouTube
and torrents beside it.

## Decision

- **A provider is a service, not a plug-in.** It answers the contract in
  `docs/download-providers.md` over HTTP and is configured by URL and token. A
  provider with a flaky or legally awkward dependency (yt-dlp, a torrent client)
  is then a process that can be stopped, sandboxed and replaced without touching
  the library server, and a third party needs no .NET. Providers in this repo are
  minimal APIs sharing `Fonoteca.Download.Contract`.
- **Fonoteca owns everything after the bytes.** `AlbumFetch` (`.part`, length
  check, atomic rename, resume), replacement (ADR 0011's rules, unchanged),
  filing and the scan stay in the API and see only `OfferedAlbum`.
- **Only a provider that describes albums is believed** (`describesAlbums`).
  Qobuz keeps ADR 0011's filing. YouTube and torrents land files under
  `Artist/Album` and a scan runs; the passes decide.
- **Every download is a row** (`DownloadJob`) carried out by `DownloadWorker`,
  so a download survives closing the dialog and restarting either side, and the
  Acquire screen, MCP and a second tab read the same list. The worker waits for
  `LibraryWorkGate` instead of refusing with 409, since nobody is at the button.
  Questions that need a person (a held album, `Unconfirmed`, `Offer`) are still
  answered in the request that starts it.
- **The worker polls only while a job is active**, as the rows are the worklist
  (ADR 0007). No sweep when idle.

## Consequences

- `QobuzDownloadService` and `/api/qobuz` are gone; MCP's four Qobuz tools became
  `list_download_providers`, `search_offered_albums`, `get_offered_album`,
  `download_album`, `download_track`, `list_downloads`.
- The Qobuz app secret, format and track delay moved to the Qobuz provider
  service. The API keeps `Fonoteca:Providers:Qobuz` (app id, token) for covers,
  discovery and shop genres.
- Sleeves from a provider's `coverUrl` are fetched only for `qobuz`: a provider
  is not trusted with a URL the server will fetch.
- A provider's `quality` is a claim, so a lossy provider can never replace a
  lossless album: replacement ranks on what was measured — the probe's reading and the analysis decode's real bit depth (`AudioAnalysis.Decided`), as the held album is ranked. A file that cannot be analysed counts as not measured and refuses the replacement. A fetch interrupted by host shutdown is kept to resume; a job cancelled while a step was in flight is never overwritten, and a provider download started by that step is forgotten.
