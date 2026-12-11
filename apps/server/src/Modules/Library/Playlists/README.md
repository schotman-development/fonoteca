# Playlists

Playlists are files: m3u8 at the top of `Playlists/` in the first music root, with paths relative to the
file, so they travel with the music and other players read them. The file is the whole truth and no table
holds any of it; every read is of the file, so another program's edit is believed.

- `PlaylistText` (pure) reads and writes extended M3U. Fonoteca's own facts are comments other players
  ignore: `#PLAYLIST:` the name, `#FONOTECA-OWNER:`, `#FONOTECA-PRIVATE`, `#FONOTECA-COMMENT:`,
  `#FONOTECA-SMART:` (the rules as JSON) and, above each line, `#FONOTECA-SONG:` (the song's id, a hash of its
  audio) and `#FONOTECA-RECORDING:`. A file with none is public and owned by nobody: every account sees and
  changes it. Comments another program wrote stay with their line. `#EXTINF` keeps the artist, title and length
  of each line, which is all that is left of a song the library has lost.
- A playlist's id is `pl-` and its file's name without the extension; a file that is not UTF-8 is read as
  Latin-1 and never written. Two playlists of one name are two files (`Name (2)`). Delete is a move to
  `Library:TrashPath`.
- `PlaylistResolver` reads every line of the playlists asked for against the index in one query (a line is
  held where a song lies at its path within the scope), and builds the summary (held count, length, missing
  count, at most four different album covers). `Key` of a line is the song id, else `missing:` and the line.
- `ILibraryPlaylists.ChangeAsync` is the one way a static playlist's songs change: the whole key list in the
  new order; a key already in the file keeps its own line and comments, a new song gets a line. Add, remove,
  reorder and rename are all this.
- Writes (`PlaylistWrites`): one at a time, and only while `ISystemFacts` allows file writes and the root is
  mounted (a root holding nothing but `Playlists` is a mount point with nothing behind it). Otherwise
  `PlaylistRefusedException`. Saving a smart playlist is the exception: writes off, it is a dry run that
  returns the preview and `Written: false`.
- `PlaylistRefresh` (an `IScanFinished`) brings the files in step after every scan, never on a timer. A line
  follows its song: where the path no longer holds the song its id names, the line takes the best copy
  wherever the id is now; where the audio at the path changed, it takes the new song; where the song is
  nowhere the line stays as written. A smart playlist is written whole again. Nothing is written where the
  text is the same, and nothing while writes are off.
- Smart playlists are rules (`SmartRules`): a tree of groups, each matching all or any of its conditions and
  groups, over fields (`SmartFields`: song title, genre, year, added; people: billed artist; album title;
  artist name; file format, bit depth, sample rate, bit rate, path), operators per field, an order (`random`
  with a seed kept in the rules, title, artist, album, year, newest, oldest) and a limit.
  `SmartRulesCheck` refuses what cannot be run (size and depth bounded) and `SmartPredicates` turns the rules
  into one `WHERE` over the songs of the index. A song is in once, as its best copy (`CopyRank`: deeper, then
  faster, then more bits). The file holds the whole library's choice, whatever the saving account may see.
- Improve (`IPlaylistImprovements`): a missing line is matched to a held song of the same folded title and
  artist (the longer tail of the same recording in another format); a better copy is what
  `IBetterQualityOffers` says a shop sells of the albums the songs are on (the Host adapts Acquisition's
  upgrade offers; none is the default) and is only suggested, since fetching costs money; a repeat is the same
  recording id, else the same folded title and artist. Missing files and repeats are applied.

Left open: `Playlists/` of the first root only; an `#EXTINF` title is read as the text after the first
` - ` as the title; a line whose path another root holds is followed by song id like any other.
