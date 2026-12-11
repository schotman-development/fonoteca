# Upgrade

Replaces held copies with better ones.

`IHeldQuality` is what the library measured of each album (the host adapts `ILibraryHeldQuality`): the
worst file's tier (lossy, CD quality, hi-res), the format line, the song count. `Upgrades.RefreshAsync` asks each
provider, for a few held albums below hi-res at a time (`AlbumsPerRefresh`, 25; oldest attempt first), to search
the album's artist and title, keeps the best edition whose artist and title fold alike (`UpgradeRule.BestMatch`)
and stores it in `acquisition.upgrade_matches` for a week, nothing found included. A provider that fails stores a
problem and no answer, and the album is asked again at the next refresh, after those not yet tried.

`UpgradeRule.IsUpgrade` is decided at each read against what the library holds then: a higher tier, and never
fewer tracks, because a replacement archives every held file. The offer's tier is its claim, held to the same
line as the library's (above 16 bit or 44.1 kHz is hi-res; an unstated depth counts as CD).

A replacement (`IDownloads.StartReplacementAsync`) is checked before anything is fetched: file writes allowed
(Kernel `ISystemFacts`), `Acquisition:ReplacedPath` set, the held album there, the same album, an upgrade. The held
files are stored on the job (`ReplacedAlbum`); at filing they move to `ReplacedPath/<job>/<root id>/<path>` (outside every
music root; checked at start) and the new files go into the folder holding most of the old ones. Other files
there (sleeve, cue) stay. A restart carries on: files already gone are skipped.
