# Breaker rules

Approved by Chris one at a time, 2026-11-27. Request: "I want you to make the download part of the server extensible. At the base make it bring your own provider. Build a provider extension for Qobuz from what we got now. Build an additional provider for youtube and one for torrenting."

R1. Whatever names a provider returns (album title, artist, track title), every file a download writes lands inside the library root or its `.fonoteca-downloads/<id>` staging folder, and no path segment it creates is over 200 UTF-8 bytes. Entry: hostile provider + `POST /api/acquire/{provider}/albums/{albumId}/download` and `.../tracks/{trackId}/download`.

R2. A track whose declared `extension` is not one Fonoteca recognises as audio, or whose body is not exactly its `Content-Length`, leaves no file at a final name in the library. Entry: hostile provider + `POST .../download`.

R3. A malformed or absurd provider answer ends that download as Failed with a message, and the API keeps serving other requests. Entry: hostile provider + `POST .../download`, then `GET /api/acquire/downloads/{id}`.

R4. An upgrade that does not complete (provider 5xx or 4xx mid-album, short body, `failed` state, a cancel via `DELETE downloads/{id}`, a restart) leaves the held album's files at their paths, byte-identical, with their rows. Entry: hostile provider + `POST .../upgrade`, `DELETE /api/acquire/downloads/{id}`.

R5. The quality a provider claims never decides a replacement: an album that arrives worse than the held one does not replace it, whatever was advertised. Entry: hostile provider + `POST .../upgrade` against a held FLAC album.

R6. An accepted download sends exactly one `POST /v1/downloads` to its provider, and a second Fonoteca POST for the same provider and album while one is active returns the same row. Entry: `POST .../download` repeated or concurrent against a request-counting provider.

R7. Ids from either side reach the provider only as one escaped path segment, and a `{provider}` that is not configured gets a 404 with no outbound request. Entry: `/api/acquire/{provider}/albums/{albumId}[/tracks/{trackId}]/...`.

R8. A provider's `/v1/*` routes refuse any request without the exact bearer token with 401 and do no work, and a provider refuses to start without a token. Entry: Qobuz provider `/v1/*`.

R9. No configured secret (provider token, Qobuz app secret or user token) appears in any `/api/acquire` response or problem `detail`, or in any provider `/v1` response. Entry: `GET /api/acquire/providers`, `/downloads`, error paths; provider `/v1/*`.

Approved by Chris one at a time, 2026-11-28. Request: "build the youtube provider". R8 and R9 above apply to the YouTube provider too.

R10. Whatever album id, track id or search text arrives, yt-dlp only ever gets an argument built from it as one argv element that is a URL starting `https://music.youtube.com/`. An id that does not match `^[A-Za-z0-9_-]{1,64}$` is refused with a 4xx and yt-dlp never runs. Entry: `GET /v1/albums?query&limit`, `GET /v1/albums/{id}`, `POST /v1/downloads`.

R11. Nothing the YouTube provider reads, serves or deletes is outside its download's directory under WorkPath. Any download id that is not a live 32-hex id gets 404 and creates no directory. Entry: `GET /v1/downloads/{id}`, `GET /v1/downloads/{id}/tracks/{trackId}`, `DELETE /v1/downloads/{id}`.

R12. Status lists a track as `ready` only with an extension matching `^[a-z0-9]{2,5}$`; that track's bytes route answers 200 with a `Content-Length` equal to the file's real size and to `sizeBytes`. Entry: `GET /v1/downloads/{id}` and `.../tracks/{trackId}`.

R13. When yt-dlp is missing, every route that needs it answers 503 and no `.done` or `.failed` marker is written; once it is back, a status read resumes the download to completion. Entry: all `/v1` routes.

R14. When yt-dlp times out, or a download is deleted while a fetch runs, no yt-dlp process or child it spawned keeps running; after `DELETE` the directory stays gone and a repeated `DELETE` succeeds. Entry: `GET /v1/albums/{id}`, `POST` then `DELETE /v1/downloads/{id}`.

R15. Two yt-dlp processes never fetch the same track of the same download at once, however many status reads arrive or restarts happen. Entry: `GET /v1/downloads/{id}`.

R16. A failure in yt-dlp's output (non-zero exit, garbage, 100 MB or malformed JSON, wrong types) ends as a problem document or a `failed` track with a reason, and the provider keeps answering, `/health` included. Entry: all `/v1` routes.

R17. The start-up cleanup removes only directories directly inside WorkPath untouched (directory mtime) for 7 days, never follows a symlink, and keeps a download touched within the week intact. Entry: provider start, then `GET /v1/downloads/{id}`.

Approved by Chris one at a time, 2026-11-28. Request: "build the torrent provider". R8 and R9 above apply to the torrent provider too. An uppercase info hash is refused, not folded; a repeat POST for one album gets a new download id reporting from the same torrent.

R18. Any album id that is not 40 lower-case hex characters, any track id that is not `t<n>`, and any download id the provider did not mint get a 4xx, and nothing is sent to Prowlarr or qBittorrent and no file is read or written. Whatever passes reaches qBittorrent only as one hash or one `fonoteca-<downloadId>` tag, never as `all` or a list split by `|` or `,`. Entry: `GET /v1/albums/{id}`, `POST /v1/downloads`, `GET|DELETE /v1/downloads/{id}`, `.../tracks/{trackId}`.

R19. The torrent added for album id X is one whose info hash (SHA-1 of the bencoded `info` dict) is X, and `t<n>` names the same file in the album detail, in status and in the bytes route. Entry: `GET /v1/albums/{id}`, `POST /v1/downloads`.

R20. A hostile .torrent (deep nesting, a string length past the end, negative or 2^63 file lengths, non-UTF-8, `..` or absolute path segments, many MB) gives a problem document or drops that result, uses bounded memory, and the provider keeps answering, `/health` included. Every listed track is an audio file with disc and position of at least 1, a title free of path separators, and no (disc, position) pair twice. Entry: `GET /v1/albums?query`, `GET /v1/albums/{id}`.

R21. Malformed Prowlarr JSON (wrong types, 100 MB, a missing or non-hex infoHash, duplicates) gives a problem document or a list without the bad entries. The provider never fetches a .torrent from a host other than Prowlarr's (`file:`, `169.254.169.254`, another local port all refused). Entry: `GET /v1/albums?query&limit`.

R22. No `/v1` response or problem `detail` contains a Prowlarr download URL, its `apikey` query value, a magnet's tracker passkey, or qBittorrent's SID cookie, error paths included. Entry: all `/v1` routes.

R23. The bytes route serves only a regular file inside DownloadsPath that qBittorrent reports for that download's torrent, and only once that torrent is complete. It never follows `..`, an absolute name or a symlink, and its `Content-Length` equals the file's real size and the status `sizeBytes`. Entry: `GET /v1/downloads/{id}/tracks/{trackId}`.

R24. Status is `ready` only when the torrent is complete, and then lists exactly the asked track ids that exist (all audio files when none were asked), unknown ids absent or `skipped`. qBittorrent's error states give `failed`, and progress stays within 0..1 (also for -1, 2 or NaN). Entry: `GET /v1/downloads/{id}`.

R25. DELETE removes only the download's tag and its state file, never the torrent or its data, and a second DELETE succeeds. A corrupt or hostile state file (bad JSON, traversal in trackIds, a non-hex albumId) gives `failed` or 404, never a 500 or a read outside StatePath. Entry: `DELETE /v1/downloads/{id}`, `GET /v1/downloads/{id}`.

R26. When Prowlarr or qBittorrent is unreachable or refuses login, the route answers 503, and a POST that could not add leaves no state file and no tag. Repeated or concurrent POSTs for one album never add a second torrent and never end in `failed`; deleting one download leaves another for the same album working. Entry: `POST /v1/downloads`, all `/v1` routes.

----

Approved by Chris one at a time, 2026-12-02. Request: "Start by building the OpenSubsonic surface, look only at the spec and navidrome for a real world reference." (step 1 of the rebuild in `apps/server`: protocol and System methods)

R27. `ping`, `getLicense` and `tokenInfo` answer ok only when exactly one valid way of signing in is used: `apiKey` alone, `u`+`p` (plain or `enc:` hex), or `u`+`t`+`s` with `t` = lowercase md5(password + salt), whether the values come in the query, the form body or both. Entry: GET/POST `/rest/{ping,getLicense,tokenInfo}[.view]`.

R28. Sign-in failures carry the spec's codes: wrong password or token or unknown user 40; invalid or empty API key 44; `apiKey` with any of `u`/`p`/`t`/`s`, or `p` with `t`/`s`, 43; a missing credential (including `t` without `s`) or missing `v` or `c` 10. Entry: as R27.

R29. After 5 failed sign-ins for one client address and username within 20 s, the next attempt gets 40 even with the right password (plain, hex or token). Other usernames and addresses are unaffected, the password works again after the window, API keys are never locked out, and no header or change of letter case gets around it. Entry: `/rest/ping` repeated.

R30. Every answer from the four methods, errors included, is HTTP 200 and a well-formed `subsonic-response` in the asked format (XML by default, JSON for `f=json`, `callback(...)` for `f=jsonp`), with `status`, `version` 1.16.1, `type`, `serverVersion`, `openSubsonic` true, and `error.code` when failed. The one exception: a missing or unusable jsonp `callback` is answered in plain JSON (reworded by Chris, 2026-12-02). Entry: GET/POST `/rest/{ping,getLicense,tokenInfo,getOpenSubsonicExtensions}[.view]`.

R31. A jsonp `callback` that is not a plain JavaScript identifier is never written back into the response. Entry: `/rest/ping?f=jsonp&callback=…`.

R32. No response contains a password, API key, computed token, exception text, stack trace or server path; an unexpected failure (code 0) carries no detail (reworded by Chris, 2026-12-02); an unknown user and a wrong password get the same code and message. Entry: all routes, error paths included.

R33. Any `1.x.y` with x up to 16 is accepted (the third number ignored); major 0 gives 20; minor above 16 or major 2 and up gives 30. Entry: `/rest/ping` signed in.

R34. A form POST answers exactly as the same GET does, with or without `.view`, for bodies up to 10 MB with any number of repeated keys. Entry: POST `/rest/*[.view]`.

----

Approved by Chris one at a time, 2026-12-03. Request: "go" (to the Playlists category of the rebuild: getPlaylists, getPlaylist, createPlaylist, updatePlaylist, deletePlaylist). R41 was dropped.

R35. A playlist is visible only to its owner, or to everyone if public; `getPlaylist` on anything else answers error 70, the same message as an id that never existed. `getPlaylists` lists exactly the visible ones, admins included. With `username=<other>`, only an admin may ask (others get 50, naming oneself is fine) and gets what that user would see, their private ones listed, though opening one still answers 70. Entry: GET/POST `/rest/{getPlaylists,getPlaylist}[.view]`.

R36. Only the owner can change or delete a playlist. Anyone else, admin included, gets error 50 on a visible playlist and 70 on a private one, for `updatePlaylist`, `deletePlaylist` and `createPlaylist` with `playlistId`. Entry: those three.

R37. A refused create, update or delete changes nothing: every account's playlists read the same before and after, and no new playlist exists, however many valid changes came with the one bad value. Entry: `/rest/{createPlaylist,updatePlaylist,deletePlaylist}`.

R38. After `updatePlaylist` the songs are those shown before, minus the listed positions (0-based, referring to the list as shown before the request; repeats remove one song; negative or past the end ignored; songs the library no longer holds are skipped by positions and stay stored), followed by every `songIdToAdd` in order, duplicates kept. Entry: `/rest/updatePlaylist`, then `/rest/getPlaylist`.

R39. On `updatePlaylist`, `public` accepts `true` or `false` in any case, anything else is error 0 (`createPlaylist` has no `public`; reworded by Chris, 2026-12-03); a `songIndexToRemove` that is not a 32-bit number is error 0. An empty or absent `name` leaves the name; an empty `comment` clears it, an absent one leaves it. `createPlaylist` without `playlistId` needs a non-empty `name` (error 10); with `playlistId` it replaces the songs with exactly the given ones and keeps the old name. Entry: `/rest/{createPlaylist,updatePlaylist}`.

R40. `songCount` equals the number of entries `getPlaylist` shows and `duration` the sum of their durations; `getPlaylists` and the `createPlaylist` answer report the same count, duration, name and public flag. Entry: `/rest/{getPlaylists,getPlaylist,createPlaylist}`.

R42. Whatever characters a name or comment holds (control characters, lone surrogates, markup), every later `getPlaylists` and `getPlaylist` still answers ok with well-formed XML and JSON. Entry: `/rest/{createPlaylist,updatePlaylist}`, then the two reads.


----

Approved by Chris one at a time, 2026-12-03. Request: "go" (to the Media annotation category of the rebuild: star, unstar, setRating, scrobble).

R43. Each account sees only its own marks. Whatever one account stars, rates or scrobbles never changes another account's `starred`, `userRating`, `playCount` or `played` on any song, album, artist or folder, and never changes what another account gets from `getStarred`, `getStarred2` or `getAlbumList2` type=starred|highest|frequent|recent. `getNowPlaying` is the one exception. Entry: `/rest/{star,unstar,setRating,scrobble}`, then the reads as a second account.

R44. A refused `star`, `setRating` or `scrobble` records nothing, for any id in the request. That covers an unknown id (error 70), an `albumId` that is not an album or an `artistId` that is not an artist (70), a playlist id given to `setRating` (70), a non-song id given to `scrobble` (70), a rating outside 0..5 (error 0), and a `time` count that is neither 0 nor the number of ids (0). A parameter that takes one value (`rating`, `submission`, and `id` on `setRating`) counts by its first value (reworded by Chris, 2026-12-03). Entry: those three methods, then every read.

R45. An album folder's id and its album id carry one mark (an album folder here is one holding that album and nothing else; Chris, 2026-12-03). Starring or rating either one shows on `getMusicDirectory` and on `getAlbum`/`getAlbumList2`, and removing it from either side clears both. An artist folder's mark never appears on a tag artist, and a tag artist's never appears on an artist folder. Entry: `star`/`unstar`/`setRating`, then `getMusicDirectory`, `getAlbum`, `getStarred`, `getStarred2`.

R46. Starring is idempotent. Starring an item already starred keeps its first `starred` time, and listing an id twice in one request does the same. `star` with no ids, and `unstar` of any id (unknown, never starred, or mixed with real ones), answer ok and clear only what was starred. After an unstar, `starred` is gone and the item leaves `getStarred`/`getStarred2`. Entry: `star`/`unstar`, then `getStarred2`, `getSong`, `getAlbum`.

R47. After `setRating` with 1..5, `userRating` shows exactly that value on the item and in `getAlbumList2` type=highest. After `rating=0`, `userRating` is absent and the item leaves `highest`. `userRating` is never output as 0. A rating that is not a whole number in 0..5 gets error 0, an empty or absent one error 10, and either leaves the previous rating as it was (reworded by Chris, 2026-12-03). Entry: `setRating`, then `getSong`, `getAlbum`, `getMusicDirectory`, `getAlbumList2?type=highest`.

R48. Each submitted `scrobble` adds one play per id given, repeats included. `playCount` rises by that amount, the song's album shows in `frequent` and `recent`, and `played` is the latest of its play times (the given `time`, or now when none is given). `submission=false` records no play. It shows only the first id in `getNowPlaying` under the caller and client `c`, replacing that account and client's earlier entry, alongside other clients' entries. The entry is gone once the song's length has passed (10 minutes when unknown). A repeated `submission` counts by its first value (reworded by Chris, 2026-12-03). Entry: `scrobble`, then `getSong`, `getAlbumList2?type=frequent|recent`, `getNowPlaying`.

----

Approved by Chris one at a time, 2026-12-03. Request: "go" (to the Media retrieval category of the rebuild: stream, download, getCoverArt, getAvatar, getLyrics, and, by Chris's choice, transcoding and hls).

R49. `stream`, `download`, `getCoverArt` and `hls.m3u8` send bytes only from what the library holds under that id; any other id is error 70, and no other file's bytes ever appear in a response. Entry: those methods.

R50. An hls link works with no credential. A change to any value it was signed with or to its signature, a link older than 12 hours, or one from an earlier server start is error 50 and starts no ffmpeg; extra parameters are ignored and a repeated one counts by its first value. No link holds the caller's password, token, salt or API key. Entry: `/rest/hls.m3u8`, then the `hlsVariant.m3u8` and `hlsSegment.ts` links it gives out.

R51. Never more ffmpeg processes than processors run at once; a request beyond that gets error 0. A client that disconnects leaves no ffmpeg running within a few seconds. Entry: `/rest/stream` (transcoding) and `hlsSegment.ts`.

R52. `download`, and for a user whose own `maxBitRate` limit is 0 or at least the file's bitrate, `stream` with nothing asking for a transcode (`format=raw`, whatever `maxBitRate` says; or no `format` or the file's own format, with `maxBitRate` absent, 0 or at least the file's bitrate), send the file byte for byte, and HTTP ranges return exactly the asked part; a Range the server cannot read (another unit, a number too large, not well formed) is ignored and gets the whole file, as does one beside an If-Range that is not the file's own date. `download` names the file, by name only, as a well-formed attachment whatever characters the name holds. Neither `stream`, `download` nor `hls.m3u8` ever counts as a play (reworded by Chris for user limits, 2026-12-03). Entry: `/rest/{download,stream}`, then `/rest/getSong`.

R53. A transcoded stream decodes as the format asked for (mp3, opus or aac; anything else, or none, gives opus), with its `Content-Type` matching, at an average bitrate not above the asked one, clamped to 32..320 kbps, by more than the encoder's usual overshoot (a quarter). A `maxBitRate` that is absent, 0, negative or not a whole number asks for no limit, and the format's default (mp3 192, opus 128, aac 256) applies. A `Range` header gets the whole stream with 200; `estimateContentLength` changes nothing, and `timeOffset` only where R87 and R89 say (reworded with Chris's approval, 2026-12-04). Entry: `/rest/stream`.

R54. For GET and form POST, the two methods the spec uses, every refusal by `stream`, `download`, `getCoverArt`, `getAvatar`, `getLyrics`, `hls.m3u8` and its links is HTTP 200 with the usual `subsonic-response` in the asked format (XML as `text/xml` for the binary ones), never mixed with audio or image bytes; HTTP's own range and cache answers aside. Every binary success carries `X-Content-Type-Options: nosniff`. No avatar is error 70, an hls song of unknown length error 0, and lyrics not found is ok with an empty `lyrics` element. Entry: all those routes.

----

Approved by Chris one at a time, 2026-12-03. Request: "go" (to the User management category of the rebuild: getUser, getUsers, createUser, updateUser, deleteUser, changePassword, with, by Chris's choice, enforced roles, users limited to music folders and an enforced maxBitRate).

R55. Only an admin may call `getUsers`, `createUser`, `updateUser` and `deleteUser`, or `getUser` or `changePassword` for another account; anyone else gets error 50 and nothing changes. Any account may call `getUser` on itself whatever its roles, and `changePassword` on itself only with settingsRole (otherwise 50). Entry: `/rest/{getUser,getUsers,createUser,updateUser,deleteUser,changePassword}`.

R56. A user whose folders exclude an item cannot see it at all. Its ids answer error 70 on every method that takes an id (browse, `getSong`, `getAlbum`, `stream`, `download`, `getCoverArt`, `hls.m3u8`, `star`, `setRating`, `scrobble`, adding to a playlist), and on the methods that take `musicFolderId`, naming an excluded one (the first value) is 70; other methods ignore it, as any unknown parameter (reworded by Chris, 2026-12-03). It never appears in folder lists, indexes, album lists, search, `getStarred`/`getStarred2`, `getNowPlaying` or any playlist, and a playlist's `songCount` and `duration` count only songs the reader can see. `unstar` and `rating=0` answer ok for any id. Entry: every `/rest` read and mark method, over a library of two or more folders.

R57. When a role is off, its methods answer error 50 and do nothing: `stream` and `hls` need streamRole, `download` needs downloadRole, `setRating` needs commentRole (also for an unknown id). No bytes are sent, no ffmpeg runs and no rating is stored. A role change applies from the next request, including to hls links handed out earlier. Entry: `/rest/{stream,download,hls.m3u8,setRating}` and the hls links.

R58. After `changePassword`, or `updateUser` with a password (clear or `enc:` hex), the old password and tokens computed from it fail with error 40 from the very next request, and the new one works as `p`, as `p=enc:` and as `t` with `s`. After `deleteUser` every credential of that account fails at once: password, token, API key (44) and hls links. A password change does not touch API keys. Entry: `/rest/{changePassword,updateUser,deleteUser}`, then `/rest/ping` and the hls links.

R59. No `updateUser adminRole=false` or `deleteUser`, the caller acting on themselves included, leaves the server without an admin: the step that would is refused with error 0 and changes nothing. `createUser` refuses, with error 0, a name that differs from an existing one only by letter case. Elsewhere a username is matched exactly. Entry: `/rest/{createUser,updateUser,deleteUser}`, then `/rest/getUsers`.

R60. A refused `createUser` or `updateUser` changes nothing: a missing username, password or email (10), `ldapAuthenticated=true`, a `maxBitRate` other than 0, 32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256 or 320, an unknown `musicFolderId` (70) or an unknown user. An accepted `updateUser` changes only what it names. `getUser` always shows the podcast, jukebox, share and videoConversion roles false and playlistRole and scrobblingEnabled true. A parameter that takes one value counts by its first value; `musicFolderId` may repeat, and every value is checked (reworded by Chris, 2026-12-03). Entry: `/rest/{createUser,updateUser}`, then `/rest/{getUser,getUsers}`.

R61. After `deleteUser`, a new account of the same name starts with no stars, ratings, plays, playlists or now-playing entry, and nobody sees the deleted account's public playlists any more. A request of the deleted account that was already running when it was deleted is outside this rule. Entry: `/rest/{deleteUser,createUser}`, then `/rest/{getPlaylists,getStarred2,getAlbumList2,getNowPlaying}`.

R62. For a user with a `maxBitRate` N above 0, `stream` sends nothing above N (within the quarter overshoot R53 allows), also for `format=raw`, a request `maxBitRate` of 0 or above N, and a format whose default is higher; a file already at or below N may still be sent byte for byte. `hls` links ask for no more than N (how far an HLS segment overshoots is a known open point). `download` still sends the original bytes. Entry: `/rest/{stream,hls.m3u8,download}`.

----

Approved by Chris one at a time, 2026-12-03. Request: "go" (to the Media library scanning category of the rebuild: getScanStatus and startScan, over a new Library interface with the host's stand-in behind it; by Chris's choice an admin or settingsRole starts a scan and count covers the caller's folders). R64 (one scan at a time) was dropped until a real scan exists.

R63. `startScan` starts a scan only for an admin or an account with settingsRole. Any other account gets error 50; a request that fails sign-in, version or client checks gets its usual error; none of these starts a scan. `getScanStatus` answers ok for every signed-in account whatever its roles, and never starts a scan (reworded by Chris, 2026-12-03). Entry: GET/POST `/rest/{startScan,getScanStatus}[.view]`.

R65. `count` is the number of songs in the folders the caller may see, never negative. It is the same in `getScanStatus` and in `startScan`'s answer for the same state. Two accounts limited to different folders each get their own count, and a change to a user's folders shows from the next request. Entry: `/rest/getScanStatus`, `/rest/startScan`, checked against what `/rest/search3` (empty query) or the folder browse lists as songs.

R66. Both methods answer with HTTP 200 and a `subsonic-response` holding a `scanStatus` with a boolean `scanning` and a whole-number `count`, in XML (attributes `scanning="true|false"`), JSON or JSONP, refusals included as in R30. Parameters they do not define (`fullScan`, `target`, `musicFolderId`, `id`, repeated or junk values) change neither the answer nor what is started; HTTP's own limits, such as 414 for a request line over about 8 KB, aside (reworded by Chris, 2026-12-03). Entry: GET/POST `/rest/{getScanStatus,startScan}[.view]`.

----

Approved by Chris one at a time, 2026-12-03. Request: "go" (to the Internet radio category of the rebuild: getInternetRadioStations and create-, update- and deleteInternetRadioStation, over a new Library interface with an in-memory stand-in behind it; by Chris's choice the URLs are http or https only and an update without homepageUrl clears the home page).

R67. Any signed-in account, whatever its roles or music folders, gets every station from `getInternetRadioStations`. A non-admin gets error 50 from `createInternetRadioStation`, `updateInternetRadioStation` and `deleteInternetRadioStation` whatever other parameters it sends (missing, unknown id or bad URL included), and the station list stays the same. Entry: GET/POST `/rest/{getInternetRadioStations,createInternetRadioStation,updateInternetRadioStation,deleteInternetRadioStation}[.view]`.

R68. A refused create, update or delete changes nothing: every station reads the same before and after, and no new station appears. This covers a missing or empty required parameter (10), an unknown id on update or delete, ids of other kinds of item included (70), and a URL refused under R69 (0). Entry: `/rest/{create,update,delete}InternetRadioStation`, then `/rest/getInternetRadioStations`.

R69. `streamUrl` and a non-empty `homepageUrl` are accepted only as an absolute `http` or `https` URL with a host and without whitespace, control or invisible format characters, and are stored as sent. Anything else is error 0 (edited with Chris's approval, 2026-12-03; format characters added by Chris, 2026-12-03). Entry: `/rest/{create,update}InternetRadioStation`.

R70. After a successful create, the list holds exactly one new station with an id no other station has, and the `name`, `streamUrl` and `homePageUrl` sent; `homePageUrl` is absent when `homepageUrl` was absent or empty. After an update that station shows exactly the new values, and `homePageUrl` is gone when the update left it out. After a delete the station is gone and a second delete gives 70. No other station changes. Entry: the four radio methods.

R71. Whatever characters a station's name or URL holds (markup, quotes, `&`, control characters, very long values), every later `getInternetRadioStations` answers ok with well-formed XML, JSON and JSONP, and no value breaks out of its attribute or string. Entry: `/rest/{create,update}InternetRadioStation`, then the list in each format.

R72. Every answer of the four radio methods is HTTP 200 with a `subsonic-response` in the format asked for, refusals included, HTTP's own limits such as 414 aside. A successful create, update or delete has no child element. Each listed station has `id`, `name` and `streamUrl`, the home page field is spelled `homePageUrl`, and parameters outside the spec (`coverArt`, `id` on create, `musicFolderId`) change nothing. Entry: the four radio methods.

Approved by Chris one at a time, 2026-12-03. Request: "go" (to the rest of Browsing in the rebuild: getArtistInfo, getArtistInfo2, getAlbumInfo, getAlbumInfo2, getSimilarSongs, getSimilarSongs2 and getTopSongs, over a new Library interface with nothing behind it; by Chris's choice the image URLs are signed links to this server's own covers, and getArtistInfo names similar artists by their folders).

R73. None of `getArtistInfo`, `getArtistInfo2`, `getAlbumInfo`, `getAlbumInfo2`, `getSimilarSongs`, `getSimilarSongs2` and `getTopSongs` shows a caller anything outside their music folders. An id the caller can see nothing of is error 70, except in `getTopSongs`, where R90 decides, and no listed song or similar artist with a real id lies only outside them. A change to a user's folders holds from the next request (reworded with Chris's approval, 2026-12-04). Entry: GET/POST `/rest/<method>[.view]`, `updateUser`.

R74. `getArtistInfo` lists similar artists by folder id, `getArtistInfo2` by tag artist id. Any other listed artist has id `-1` and appears only with `includeNotPresent=true`; in `getArtistInfo` that includes a held artist without a folder. Entry: `/rest/{getArtistInfo,getArtistInfo2}`.

R75. `count` is 20 for similar artists and 50 for similar and top songs unless given; at most 500; 0 or negative means none; a value that is no 32-bit whole number gives the default. No list holds more than that, though `getArtistInfo` may hold fewer after leaving out artists. `includeNotPresent` (artist info only) takes true or false in any case, anything else is error 0. A repeated parameter counts by its first value. Entry: `/rest/{getArtistInfo,getArtistInfo2,getSimilarSongs,getSimilarSongs2,getTopSongs}`.

R76. A missing or empty `id` is error 10 for the first six methods, and an id the library holds nothing for is error 70 there. `getTopSongs` takes `id` or `artist` as R90 says. An artist name matching nothing gives an ok, empty `topSongs` (reworded with Chris's approval, 2026-12-03 and 2026-12-04). Entry: the seven methods.

R77. Each image URL is under the scheme, `Host` header and path base of the request, holds no password, token, salt or API key, and loads without signing in, asking for 300, 600 or 1200 pixels. It shows only the cover and size it was made for. A changed or removed value, a link older than 12 hours or from an earlier server start, or a deleted account (also one recreated under the same name) is error 50; a cover the account may no longer see is error 70. No refusal carries image bytes (reworded with Chris's approval, 2026-12-03). Entry: `smallImageUrl`, `mediumImageUrl` and `largeImageUrl` of the info methods, then GET `/rest/coverLink.view`.

R78. Every answer of the seven methods is HTTP 200 with a `subsonic-response` in the format asked (XML, JSON, JSONP), over GET and form POST, refusals included; a `jsonp` request without a usable callback is refused as plain JSON (reworded with Chris's approval, 2026-12-03). Success always has the element (`artistInfo`, `artistInfo2`, `albumInfo` for both album methods, `similarSongs`, `similarSongs2`, `topSongs`), with unknown text fields left out. Any signed-in account may call them, whatever its roles. Entry: the seven methods.

Approved by Chris one at a time, 2026-12-04. Request: "Build it" (`getPlayQueue` and `savePlayQueue` as the next category, without bookmarks; by Chris's choices a `current` naming none of the ids becomes the first song, songs not held are kept and skipped, a lost current song gives way to the next one, and a queue never saved is empty).

R79. Each account has its own play queue. A save by one account never changes what another account's `getPlayQueue` returns, `username` is always the caller's, and any signed-in account may call both methods whatever its roles. After `deleteUser`, a new account with the same name starts with the never-saved queue. Entry: `/rest/{savePlayQueue,getPlayQueue}`, `/rest/{createUser,updateUser,deleteUser}`.

R80. After a save of songs the caller can see, with a `current` among them and a `position` that is a whole number of 0 or more, `getPlayQueue` lists exactly those songs in the order sent, plus that `current` and `position`. `changedBy` is the save's `c`, and `changed` is an ISO 8601 time between the start and end of the save request. A later save replaces the whole queue and never mixes with an earlier one (reworded with Chris's approval, 2026-12-04). Entry: `savePlayQueue`, then `getPlayQueue`.

R81. A `current` that is missing, empty or not among the ids sent, held or not, makes the first song sent current, and the sent `position` goes with it. A `position` that is absent, not a whole number or negative is stored as 0. A repeated `current` or `position` counts by its first value. Where the current song cannot be shown, R82 decides (reworded with Chris's approval, 2026-12-04). Entry: `savePlayQueue`, then `getPlayQueue`.

R82. A save is never refused because of its songs. Ids the library does not hold, ids that are not songs, and songs outside the caller's music folders are stored as sent, left out of `getPlayQueue`, and shown again in their place once held or visible. When the saved current song is left out, the first remaining song after it becomes current, else the last remaining one before it, with position 0. Entry: `savePlayQueue`, `getPlayQueue`, `updateUser` (`musicFolderId`).

R83. Whenever `getPlayQueue` lists any entry, `current` is present and is the id of one listed entry, and `position` is a whole number of 0 or more. When nothing is listed, neither `current` nor `position` appears. Entry: `getPlayQueue` after any sequence of saves and folder changes.

R84. An account that never saved, and one whose last save had no ids, gets ok with a `playQueue` holding its `username` and no entries. The never-saved queue has an empty `changedBy` and `changed` in the year 1. Entry: `getPlayQueue`; `savePlayQueue` with no `id`.

R85. `getPlayQueue` and `savePlayQueue` answer HTTP 200 with a `subsonic-response` in the format asked (XML, JSON, JSONP), over GET and form POST; a `jsonp` request without a usable callback is refused as plain JSON, and HTTP's own limits such as 414 are aside. `savePlayQueue` has no child element on success. Each entry has the same fields `getSong` gives that song for the same caller, including that caller's own `starred` and `userRating`. Parameters `getPlayQueue` does not define change nothing. Entry: both methods, plus `getSong`, `star`, `setRating`.

## 2026-12-04: transcodeOffset, topSongsByArtistId and indexBasedQueue

Request: "go", after "Claude recommends the next three small extensions together. `transcodeOffset`: adds `timeOffset` to `stream`. `topSongsByArtistId`: adds `id` to `getTopSongs`. `indexBasedQueue`: adds `getPlayQueueByIndex` and `savePlayQueueByIndex`, so a queue holding the same song twice keeps its place."

R86. `getOpenSubsonicExtensions` lists `apiKeyAuthentication`, `formPost`, `transcodeOffset`, `topSongsByArtistId` and `indexBasedQueue`, each once with versions `[1]`, signed in or not, in XML, JSON and JSONP, and every method or parameter they name is answered. Later extensions may be added. Entry: `/rest/getOpenSubsonicExtensions`, `stream` with `timeOffset`, `getTopSongs` with `id`, `getPlayQueueByIndex`, `savePlayQueueByIndex`.

R87. When `stream` transcodes a song of known length and `timeOffset` is a whole number from 1 to the length minus 1, the audio lasts the length minus the offset (within about a second), in the format and bitrate R53 gives. Missing, empty, 0, negative, fractional, non-numeric, too large or at or past the end gives the whole song (reworded with Chris's approval, 2026-12-04). Entry: `/rest/stream` with `format` or `maxBitRate` and `timeOffset`.

R88. `timeOffset` never changes a send of the original file: `stream` sends it byte for byte whatever the offset, a `Range` request returns exactly that part, and `hls.m3u8` and its segments are the same with or without it. Entry: `/rest/stream` (`format=raw`, no format, the file's own format), `/rest/hls.m3u8`.

R89. For a song of unknown length, a positive whole `timeOffset` on a transcode is applied as given: the audio starts there, the request ends, the server keeps answering, and no ffmpeg is left running. An offset past the end may give no audio or error 0. An offset above 2147483647 counts as no offset (reworded with Chris's approval, 2026-12-04). Entry: `/rest/stream` on the unknown-length song with a transcode format.

R90. In `getTopSongs` a non-empty `id` decides alone: `artist` changes nothing. With both missing or empty it is error 10. An id the caller cannot see or the library does not hold gives an ok, empty `topSongs` list, the same as an id that never existed. Entry: `/rest/getTopSongs`, `updateUser` (`musicFolderId`).

R91. After `savePlayQueueByIndex`, `getPlayQueueByIndex` lists the visible songs in the order sent and `currentIndex` points at the saved slot counted over those shown, so a song queued twice keeps its slot; a hidden slot falls back as in R82. `getPlayQueue` shows the same queue. `savePlayQueue` with a `current` queued twice means the first. Entry: `savePlayQueueByIndex` or `savePlayQueue`, then both getters.

R92. In `savePlayQueueByIndex` with ids, a `currentIndex` that is missing, not a whole number, negative or not below the number of ids sent (hidden ones counted) is error 10 and the stored queue is unchanged. A repeated one counts by its first value. With no `id` parameter the queue is cleared whatever `currentIndex` says; an empty `id=` counts as an id. A bad `position` is 0. Entry: `/rest/savePlayQueueByIndex`, then both getters.

R93. R79 and R83-R85 hold for `savePlayQueueByIndex` and `getPlayQueueByIndex` too, with `playQueueByIndex` and `currentIndex` in place of `playQueue` and `current`; `currentIndex` is from 0 to the number of entries minus 1, and absent with no entries. Entry: both methods, `createUser`, `deleteUser`, `updateUser`.

## 2026-12-04: songLyrics

Request: "go", after "Next is the `songLyrics` extension: `getLyricsBySongId`, which returns a song's lyrics with line timings." Chris chose versions 1 and 2, with the spec's musts enforced in the surface.

R94. With `enhanced=true`, whatever the file holds: the cues in a `cueLine` are in start order and never overlap; no cue ends before it starts; every cue has an `end` or none does; `byteStart` and `byteEnd` lie inside the UTF-8 bytes of `cueLine.value` and cover exactly the cue's `value`. The same holds in XML and JSON. Entry: `getLyricsBySongId`.

R95. A track with `agents` has unique ids, exactly one `main`, only the roles `main`, `voice`, `bg` and `group`, and every `cueLine` names one of them; the main agent's `cueLine` comes first on a line. Without `agents` no `cueLine` has `agentId`. Two `cueLine`s on one line always mean `agents` are present, and `agents` never appear without `cueLine`s. Entry: `getLyricsBySongId` with `enhanced=true`.

R96. `synced` is true only when every line of the track has a start, and synced lines are in start order. An unsynced track has no `start`, `end` or `cueLine`. A line has an `end` only where the file gave one, never before its `start`. Each `cueLine`'s `index` points at the line it was timed for, after sorting. Entry: `getLyricsBySongId`, with and without `enhanced=true`.

R97. Without `enhanced`, or with `false` in any case, only main-kind tracks are listed, with no `kind`, `end`, `cueLine` or `agents`, and with the same line texts and starts as the enhanced answer. With `true` in any case every track is listed with its `kind`. Any other value, empty included, is error 0. A repeated `enhanced` counts by its first value (reworded with Chris's approval, 2026-12-04). Entry: `getLyricsBySongId`.

R98. A missing or empty `id` is error 10. An unknown song, an id that is no song, or a song outside the caller's music folders is error 70. A visible song with no lyrics is ok with an empty `lyricsList`. Every track has a `lang`, `und` where the file gives none or only blanks, meaning whitespace and characters XML cannot hold (reworded with Chris's approval, 2026-12-04). HTTP 200 in XML, JSON and JSONP over GET and form POST. Entry: `getLyricsBySongId`.

R99. Whatever the lyrics hold, XML, JSON and JSONP parse. Characters XML cannot hold are dropped from XML text; in `cueLine` and `cue` values and in agent ids they are dropped in JSON too. All other text, line breaks included, reads back unchanged. A voice with no usable word (none left after that dropping, or each cutting a surrogate pair) has no `cueLine` (reworded with Chris's approval, 2026-12-04). Entry: `getLyricsBySongId` in all three formats.

R100. `getOpenSubsonicExtensions` lists `songLyrics` exactly once with versions `[1, 2]`, signed in or not, in XML, JSON and JSONP. Entry: `getOpenSubsonicExtensions`.

Approved by Chris one at a time, 2026-12-04. Request: "go" (to the `playbackReport` extension of the rebuild: reportPlayback and the timeline fields of getNowPlaying).

R101. A refused `reportPlayback` changes nothing: `getNowPlaying`, `playCount`, `played`, `frequent` and `recent` read exactly as before. Refused means: `mediaId`, `mediaType`, `positionMs` or `state` missing or empty (error 10); `podcast`, an unknown id, a non-song or a song outside the caller's folders (70); another `mediaType`, a `positionMs` that is not a whole number from 0, a `state` outside `starting`, `playing`, `paused` and `stopped`, a `playbackRate` that is 0, negative, NaN or Infinity, or an `ignoreScrobble` other than true or false in any case (0). A repeated parameter counts by its first value (reworded by Chris, 2026-12-04). Entry: `reportPlayback`, then `getNowPlaying`, `getSong`, `getAlbumList2?type=frequent|recent`.

R102. A `stopped` report matching a listed playback of the same song, account and client `c`, without `ignoreScrobble=true`, adds exactly one play when `positionMs` is at least half the song or 240000 (240000 alone where the length is unknown), and none below that. The reported position is trusted even if little time has passed. The play is dated at the stop. Entry: `reportPlayback`, then `getSong`, `getAlbum`, `getAlbumList2?type=frequent|recent`.

R103. A playback counts at most once through `reportPlayback`; a submitted `scrobble` counts on its own. A stop that matches nothing (another client, song or account, never started, already stopped or expired) counts and changes nothing. A stop with `ignoreScrobble=true` ends the listing without a play. Any later non-stop report opens a new playback that can count again (reworded by Chris, 2026-12-04). Entry: `reportPlayback`, then `getNowPlaying`, `getSong`.

R104. After a non-stop report, `getNowPlaying` lists that song once (except a repeated `starting` for the song already `playing` on that client, which is dropped; Chris, 2026-12-09) under the caller and client `c`, with `state` and `playbackRate` as reported (1 when not given or not a number). `positionMs` is the reported position, moved on only while `playing` by elapsed time times rate, never past the song's length. `minutesAgo` counts from the last report. Entries from `scrobble` `submission=false` have no `state`, `positionMs` or `playbackRate`. Entry: `reportPlayback`, `scrobble`, `getNowPlaying`.

R105. A playback with no stop stays listed until 30 minutes after its planned end, then is gone and can no longer count. The planned end is the last report's time plus the remaining length divided by the rate, in every state. An unknown length counts as 10 minutes. No listing from a report lasts more than one day after it. Entry: `reportPlayback`, `getNowPlaying`.

R106. A non-stop report or a `scrobble` `submission=false` replaces only that account and client's entry; other clients' and accounts' entries stay. A matching `stopped` report still counts against an entry that a `scrobble` put there. Entry: `reportPlayback`, `scrobble`, `getNowPlaying`.

R107. The account rules for `scrobble` hold for `reportPlayback`: plays go only to the reporting account, entries are hidden from users whose music folders exclude the song, and a deleted and recreated account starts with no entry and no plays. Entry: `reportPlayback`, `updateUser`, `deleteUser`, `createUser`, then the reads.

R108. `getOpenSubsonicExtensions` lists `playbackReport` exactly once with versions `[1]`, signed in or not. A successful `reportPlayback` is HTTP 200 with an empty `subsonic-response` in XML, JSON and JSONP over GET and form POST, and needs no role. Entry: `getOpenSubsonicExtensions`, `reportPlayback`.

## 2026-12-04: transcoding and sonicSimilarity

Request: "Do both" (the `transcoding` and `sonicSimilarity` extensions).

R109. `getTranscodeDecision` answers only POST; GET is HTTP 405. Every other answer is HTTP 200 with a `subsonic-response` (XML, JSON or JSONP): a missing `mediaId` or `mediaType` is error 10, an account without the stream role is 50, `mediaType=podcast` is 70, any other type is 0, and an unknown song or one outside the caller's folders is 70. The role is checked before the parameters (reworded by Chris, 2026-12-04). Entry: `POST /rest/getTranscodeDecision[.view]`.

R110. These bodies get error 0 and no `transcodeParams`: over 64 KiB, invalid JSON, a JSON value that is not an object, an unknown protocol, limitation name, comparison or codec profile type, a negative number, a null inside a list, or a non-numeric value in a numeric limitation. Missing fields are accepted, as is a limitation lacking name, comparison or values, which is ignored. Entry: `POST /rest/getTranscodeDecision`.

R111. `canDirectPlay` and `canTranscode` are never both true. `transcodeParams` is present exactly when one is true, `errorReason` exactly when neither is. `transcodeReason` holds one string per direct play profile sent (none when direct play is possible). Entry: `POST /rest/getTranscodeDecision`.

R112. Direct play is never offered when every direct play profile fails one of: a protocols list that is empty or contains `http`, matching container and codec (aliases included), the channel limit, `maxAudioBitrate`, the account's `maxBitRate`, or a required limitation for the file's codec. A required limitation on a value the server does not know is unmet. A bit-depth limitation counts only for lossless files (reworded by Chris, 2026-12-04). Entry: `POST /rest/getTranscodeDecision`.

R113. A transcode comes from the first usable profile in list order and: is `http` and opus, mp3, aac (LC) or flac; has at most 2 channels and no more than the profile allows; opus is 48000 Hz; a lossy bitrate is 32k to 320k (opus 256k), never above either client limit, the account's `maxBitRate` or a lossy source's own rate; flac only from a lossless source and only where the source's bitrate is within every bitrate limit, with no `audioBitrate` and 16 or 24 bit; no required limitation of the target codec is broken; a bit-depth limitation counts only for lossless targets (reworded by Chris, 2026-12-04). Entry: `POST /rest/getTranscodeDecision`.

R114. `getTranscodeStream` answers 410 to `transcodeParams` that were altered, are over 12 hours old, name another `mediaId`, belong to a file changed since, come from before a server restart, or are now above the account's lowered `maxBitRate`. They hold no password, token, salt or API key. They are not tied to the account: another account with access to the song can use them, under its own limits. Entry: `getTranscodeDecision`, then `getTranscodeStream`.

R115. `getTranscodeStream` refuses with an HTTP status and plain text, never audio or an envelope: 400 missing `mediaId`, `mediaType` or `transcodeParams`, or a bad `mediaType`; any `transcodeParams` that does not hold is 410; a missing `v` or `c`, or an unsupported version, is 400 before sign-in is looked at; a request the web server itself refuses for its length is outside the rule; 401 not signed in, 403 no stream role, 404 unknown or unseen song, 410 as in R114, 503 over the transcode limit. A client that disconnects leaves no ffmpeg after a few seconds. An unreadable or negative `offset` is not an error and counts as 0, like `timeOffset` on `stream` (reworded by Chris, 2026-12-04). Entry: `getTranscodeStream` (GET and form POST).

R116. The audio sent decodes with `transcodeStream`'s codec, channels, sample rate and bit depth, and averages at most a quarter above `audioBitrate`. With `offset` from 1 to length minus 1 it lasts length minus offset, within about a second; at or past the end the whole song plays. Direct-play params send the original file byte for byte whatever the offset, with exact `Range` answers. Entry: `getTranscodeDecision`, then `getTranscodeStream`.

R117. For `getSonicSimilarTracks` and `findSonicPath`: a missing id is error 10; an unknown or unseen song, or an id that is no song, is 70; a song with no analysis gets an empty `sonicMatch`; the analysis is asked for at most `count` (default 10 and 25, at most 500, a path at least 2); each `similarity` is 0 to 1 or exactly -1; entries carry the caller's own star, rating and play count. The order, the length of the list, folder limits on entries and a path's two ends are the analysis's job, not the surface's. Entry: `getSonicSimilarTracks`, `findSonicPath`.

R118. `getOpenSubsonicExtensions` lists `transcoding` and `sonicSimilarity` once each with versions `[1]`, in XML, JSON and JSONP, signed in or not. Entry: `getOpenSubsonicExtensions`.

## 2026-12-05: the library scan

Request: "go", accepting "the Library scan next: walk a music folder, read the files' tags, build an index, and answer
browsing from it", with the decisions in DESIGN.md. Rules approved by Chris; R120 as Chris decided it (links in the
music folders are trusted).

R119. A scan that cannot see files removes nothing. When a root is missing or emptied, a folder or file is unreadable, or ffmpeg/ffprobe cannot run, everything seen before stays, with the same ids, stars and song count. Entry: `startScan`, then `getScanStatus`, `getIndexes`, `getAlbum`, `search3`, `getStarred2`.

R120. Whoever can write in a music folder is trusted, links included. No path or id a client gives reaches a file the library did not list. Entry: `stream`, `download`, `getCoverArt`, `getLyricsBySongId`, `getLyrics`, `getMusicDirectory`.

R121. Tags and file names are untrusted. A hostile file never stops the scan, the other files are still indexed, and every later answer is valid XML and JSON with no negative number where a count, track or year is meant. Entry: `startScan`, then every browse, list and search method.

R122. A song's id follows its audio. Changing only tags keeps the id and its stars. Different audio never shares an id. Identical audio in two albums is one id listed in both, and asking by that id serves a copy the caller is allowed to see. Entry: `getAlbum`, `getSong`, `stream`, `star`, `getStarred2`.

R123. Ids depend on the files alone. Rescanning, dropping the index and rebuilding it, or stopping the server mid-scan and scanning again all give the same ids, and no file is indexed twice. Albums in two folders are two albums even with the same tags; identical audio is one song id in both (reworded by Chris, 2026-12-05). Entry: `startScan`, a restart, a dropped `library` schema; `search3` with an empty query, `getArtists`, `getAlbumList2`.

R124. An album is exactly the files in one album folder that share an album tag (ignoring case, accents and outer spaces). Subfolders named like `CD1`, `Disc 2` or `Disk 3` count as the album folder; any other subfolder is an album folder of its own, not part of its parent (reworded by Chris, 2026-12-05). A file without an album tag is in no album. Entry: `getAlbum`, `getAlbumList2`.

R125. When an album folder is moved or renamed inside the music folders with the same songs in it, then scanned, the album's stars and ratings move to its new id and none is left on the old one. A move that also adds or removes songs need not carry them. Entry: `star albumId`, move, `startScan`, `getStarred2`, `getAlbum`.

R126. An artist with a MusicBrainz artist id is that id. Without one it is the name, ignoring case and accents. A name without an id joins a tagged artist only where exactly one has that name; with two or more it stays an artist of its own. Entry: `getArtists`, `getArtist`.

R127. After a finished scan, added and deleted files in readable folders show, and so does a change to a file whose size or modification time changed (reworded by Chris, 2026-12-05; a change keeping both is not seen). A deleted song's id answers error 70 everywhere and leaves every list and the count. Exception: a music folder left with no audio at all is treated as unmounted and nothing is removed. Entry: `startScan`, then `getSong`, `stream`, `search3`, `getScanStatus`.

R128. After a finished scan, `stream` and `download` never send, under a song id, audio other than that id's. Between a file being replaced and the next scan, the new bytes may be sent. Entry: `stream format=raw`, `download`.

R129. `getCoverArt` serves only bytes beginning as JPEG, PNG, GIF or WebP, always under that image type with `nosniff`, whatever the image files or the type stated inside an audio file claim. A broken image may be served (reworded by Chris, 2026-12-05). Entry: `getCoverArt`.

R130. Only one scan runs at a time. `startScan` during a scan, or a timer tick during one, starts no second scan, and no file is indexed twice. Entry: `startScan` in parallel, `Library__ScanInterval`.

## 2026-12-06: Listening storage

Request: "go", accepting "Listening in PostgreSQL" as the next piece, with the decisions in DESIGN.md. Rules approved by
Chris; R133 with the start check Claude proposed; R138 with the new id's marks staying.

R131. Whatever was stored survives a restart with the same key: accounts, roles, passwords (as `p`, `p=enc:` and `t` with `s`, non-ASCII ones included), hearts with their first `starred` time, ratings, plays (`playCount`, `played`, `frequent`, `recent`), playlists (owner, name, comment, public, song order) and play queues (entries, `current`, `position`, `changedBy`). Only `getNowPlaying` comes back empty. Entry: every `/rest` write, a restart, then the reads; also `changePassword` just before the restart.

R132. No password and no key is readable at rest or in output. No row in the `listening` schema holds a password in plain text, hex, base64 or md5, nor the key. The console prints no password except the first admin's single line, and never the key. Entry: `createUser`, `updateUser`, `changePassword`, a dump of schema `listening`, the console output.

R133. The server starts only with exactly one of `Listening__PasswordKeyFile` and `Listening__PasswordKey`, holding base64 of exactly 32 bytes; white space around it, such as a file's line ending, is ignored (reworded by Chris, 2026-12-06). Anything else (neither, both, a missing file, bad base64, 31 or 33 bytes) exits non-zero, serves no `/rest` request and changes no row. A different valid key, with accounts stored, also refuses to start, so no sign-in answers 500 and no stored password is overwritten; the original key works again later. Entry: host start with varied settings, then `ping` with `u`/`p` and `u`/`t`/`s`.

R134. Only on a database with no accounts does a start create exactly one account, `admin`, with every role this server has (not those of the excluded features) and a random password printed once that signs in. Every later start creates nobody and prints no password. Two fresh databases get different passwords. If the console is closed the password is lost, which this rule accepts (reworded by Chris, 2026-12-06). Entry: host start and restart, `getUsers`, the console output; two hosts started at once on one empty database.

R135. Account integrity holds under concurrency and across restarts. Parallel `createUser` calls for names differing only in case leave at most one. Parallel demotions or deletions of the remaining admins always leave at least one admin. A name signs in only as written (`ADMIN` never signs in as `admin`). Entry: `createUser`, `updateUser adminRole=false`, `deleteUser` in parallel, `getUsers`, `ping`.

R136. `deleteUser` removes every row the account owns in `hearts`, `ratings`, `plays`, `playlists` and `play_queues` and no other account's rows, and a restart brings none back. A new account of the same name starts empty, before and after a restart. Entry: `deleteUser`, `createUser`, restart, row counts in `listening`.

R137. Concurrent writes by one account never fail, never lose an acknowledged write and never leave a mixed state. Removals by index apply to the list as it is when their turn comes, so what they remove depends on the order (judged by Chris, 2026-12-06). N parallel scrobbles add exactly N plays, parallel stars of one id leave one heart, parallel `savePlayQueue` calls leave exactly one of the sent queues, whole. Entry: `scrobble`, `star`, `setRating`, `savePlayQueue`, `updatePlaylist` in parallel.

R138. When a scan changes an album's id, every account's heart, rating and plays move to the new id, none stay on the old one, and it persists after a restart. Where an account already hearted or rated both ids, the new id's heart and rating stay and the old one's are dropped. This covers an album whose files all move to one new id; a merge or split leaves marks on the old id (reworded by Chris, 2026-12-06). Entry: `star`, `setRating`, `scrobble`, move the album folder, `startScan`, then `getAlbum`, `getAlbumList2` (frequent, recent, highest, starred), `getStarred2`.

R139. A NUL in a name, comment, username, email, password or client name, where the method stores it, is refused with nothing changed, and so is a username over 100 characters. Any other text, including very long names and comments and invalid UTF-8 (which the surface keeps as the escape text), is stored and read back exactly. The server keeps answering other requests, with no internal error (reworded by Chris, 2026-12-06). Entry: `createPlaylist`, `updatePlaylist`, `createUser`, `changePassword`, `savePlayQueue` with a client name `c`.

R140. Every `apiKey`, of any value, is refused on every method and nothing changes: error 44 where it is the only credential, error 43 where it comes with `u`, `p`, `t` or `s` (reworded by Chris, 2026-12-06). Entry: any `/rest` method with `apiKey=`.
