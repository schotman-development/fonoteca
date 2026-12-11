# Wanted

What the artists an account follows have out, as download providers offer it, that the library
does not hold. Refreshing asks each provider to search each followed artist's name, at most once a
day per artist and provider, and keeps the answer for every account; reading drops what the library
holds and what the account dismissed. See DESIGN.md, "Acquisition: Follow and Wanted".

A want (`POST /api/wanted/wants`) is an album an account asked for by artist and title, with a year and a MusicBrainz
release group where known, kept beside follows (`acquisition.wants`, at most 500 an account). It is listed as
`Requested` while the library lacks it, with whatever the artist's cached provider searches offer of it, none
included. Upgrades are listed as `Upgrade` with the held and offered formats. A row's offers say whether their
provider can download. `GET /api/wanted/offers/{providerId}/{albumId}?heldAlbumId=` opens one offer with its tracks
and which of them the held album has (by title, or by disc and number).
