# WebApi

The JSON API under `/api` that the web client uses: sign-in with a cookie session, the signed-in
account (password, API keys, picture, ListenBrainz), account administration and the library scan.
Other programs use OpenSubsonic with an API key; a key is not accepted here.

`Session/` holds the sign-in routes, the cookie (HttpOnly, SameSite=Strict, path `/api`, 30 days, sliding)
and the two filters every route has: `SameSiteOnlyFilter` refuses a change made by a page of another
site (by `Sec-Fetch-Site`, else `Origin`), and `SignedInFilter` closes everything but sign-in to a visitor
with no session. `Accounts/` is the signed-in account and, for an administrator, every account;
`Library/` is the scan. A route that changes something names the role it needs: administration takes
`admin`, a scan `admin` or `settings`, a password change `settings`. Wrong passwords count in
`SignInLimiter`, shared with OpenSubsonic, and a lockout is answered as a wrong password.

It has no options of its own. The host registers what it needs of the Listening and Library modules
(listed on `WebApiSurface`) and calls `MapWebApi`.

Shared by every screen: `GET /api/passes` (the seven-step flow, a step no module runs is `NotAvailable`),
`GET /api/needs-you` and `/count`, `GET /api/system` (`fileWritesAllowed`; which providers lack their secret,
for an administrator only), the cookie-session media routes `GET /api/media/songs/{id}/stream` (stream role,
the account's folders, never above its bit rate limit, ranges for the original) and
`GET /api/media/covers/{id}?size=`, and the OpenAPI document at `/openapi/v1.json`. The document is built
by hand in `OpenApi/` from the mapped routes, since the generating package is not in the pinned set: it has
paths, parameters, bodies, the session scheme and a response only where a route says `Produces`.

Its tests run the surface on an in-memory server over a real Listening module and a PostgreSQL in podman
(`systemctl --user enable --now podman.socket`), from `apps/server`:

```sh
dotnet run --project tests/Fonoteca.WebApi.Tests
```

The catalogue is read under `/api/library` (all signed in, all within the account's folders; `Library/`):
`artists` (`q`, `show=all|albumArtists|following`, `sort=name|mostAlbums`, `offset`, `count`), `artists/{id}`
(with MusicBrainz facts), `artists/{id}/releases` (release groups by kind, held and wanted),
`artists/{id}/biography` (text, source, licence), `albums` (`q`, `health=noMusicBrainz|incomplete|noCover`,
`status=upgrade|duplicate|unidentified`, `sort`, paging), `albums/{id}` with `/editions`, `/credits`, `/tags`,
`songs`, `folders`, `folders/{id}`, `files/{id}`, `search` (`q`, `kind=artist|album|song|work`) and
`summary` (Home's figures). Enum values are names in any case; a count is clamped to 1..200, an offset to 0,
a text over 200 characters is refused. Following is joined by folded name from the account's follows,
wanted by folded artist and title from its wanted list.


## Needs-you queues

`/api/needs-you/{duplicates,incomplete,damaged}`: GET lists the open questions, GET `/{id}` gives one
with `position`, `total`, `previousId` and `nextId`, POST `/{id}/decision` answers it (administrator
only; duplicates take `{copyId}`, the others no body) and returns `{nextId}`. A question not open is 404.
`/api/needs-you/unidentified` is the same queue plus the two-step flow: `/{id}/candidates?q=` (releases by typed
words or a release id, else by the folder's tags), `/{id}/compare?release=&disc=` (files beside a disc, "N of M
fit within 2 s"), `/{id}/preview?release=&disc=&leftOut=` (what filing changes), POST `/{id}/decision`
`{release, disc, leftOut}`, `/{id}/not-an-album` (both administrator's) and `/{id}/skip` (any account,
keeps nothing). Refusals: 404 no such release or disc, 400 a file not the folder's, 422 files with no track,
503 MusicBrainz down. The upgrade queue is another piece.

## Writing and the file manager

`PUT /api/library/files/{id}/tags`, `PUT /api/library/albums/{id}/tags` (tags edit and write; cover art role or
admin), `POST …/tags/plan` (the diff, nothing written), `GET /api/library/albums/{id}/history`,
`POST /api/library/albums/{id}/undo` (admin; body `entryId`), `POST /api/library/folders/{id}/rename` and
`…/trash` (admin; body `name` of the entry or none for the folder), `POST /api/library/folders/{id}/files?name=`
(raw body; upload role), `POST /api/needs-you/unidentified/{id}/write` (admin).

## Playlists

`/api/playlists` (all signed in; the Library's files): `GET` the list (id, name, path, `isSmart`, `songCount`,
`durationSeconds`, `missingCount`, `changed`, up to four `coverIds`), `POST {name}` an empty static playlist,
`GET /{id}` with every line (held or missing, with the text a missing line kept) and a smart playlist's rules,
`PATCH /{id}` `{name, comment, isPublic}`, `DELETE /{id}` (to the trash), `POST /{id}/songs {songIds}`,
`DELETE /{id}/lines/{position}`, `PUT /{id}/order {order}` (every position once), `GET /smart/fields`,
`POST /smart/preview {rules}` (unsaved rules), `POST /smart {name, rules}`, `PUT /{id}/rules {rules}` (both
answer `written: false` as a dry run while file writes are off), `GET /{id}/improvements` and
`POST /{id}/improvements/{missing-files|duplicates}`. A better copy is a download: the items carry the provider
and offered album for `/api/downloads`. A private playlist of another account is 404, changing a playlist one
may see but does not own 403, a refused write (writes off, root unmounted, file not UTF-8, no trash) 409,
rules the library cannot run 400.

An account view carries `displayName` and `roleText` (Admin, Settings, Upload, Download, Covers, Play; no Playlists or Comment). `GET /api/accounts` is administrator only.
